using FFmpegInteropX;
using SinaiPlayer.Lib.Enums;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models; 
using SinaiPlayer.Lib.Services.Requests;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace SinaiPlayer.Lib.Services
{
    /// <summary>
    /// UWP has no <c>DispatcherQueue.TryEnqueue</c> — this shim gives
    /// <see cref="CoreDispatcher"/> the same call shape so the rest of this
    /// file (ported from the WinUI 3 / Windows App SDK version) needs no
    /// further changes wherever it called <c>_ui.TryEnqueue(...)</c>.
    /// </summary>
    internal static class CoreDispatcherExtensions
    {
        public static bool TryEnqueue(this CoreDispatcher dispatcher, DispatchedHandler action)
        {
            if (dispatcher.HasThreadAccess)
            {
                action();
            }
            else
            {
                _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, action);
            }
            return true;
        }
    }

    /// <summary>
    /// Singleton media-playback service.
    /// MUST be initialised once on the UI thread via <see cref="Initialize"/>.
    /// </summary>
    public sealed class MediaPlayerService : INotifyPropertyChanged, IDisposable
    {
        // ───────────────────────────────────────────────────────────────────────
        //  Singleton
        // ───────────────────────────────────────────────────────────────────────

        private static MediaPlayerService _instance;
        private static readonly object _lock = new();

        /// <summary>Returns the singleton after <see cref="Initialize"/> has been called.</summary>
        public static MediaPlayerService Instance
        {
            get
            {
                lock (_lock)
                    return _instance
                        ?? throw new InvalidOperationException(
                            "Call MediaPlayerService.Initialize(dispatcherQueue) first (e.g. in App.OnLaunched).");
            }
        }

        /// <summary>
        /// Creates the singleton.  Call exactly once from the UI thread
        /// (e.g. in App.OnLaunched or MainWindow constructor).
        /// </summary>
        public static void Initialize(CoreDispatcher uiDispatcher)
        {
            lock (_lock)
                _instance ??= new MediaPlayerService(uiDispatcher);
        }

        // ───────────────────────────────────────────────────────────────────────
        //  Private state
        // ───────────────────────────────────────────────────────────────────────

        private readonly MediaPlayer _player;
        private readonly CoreDispatcher _ui;
        private SystemMediaTransportControls _smtc;

        // Keep the stream backing the current SMTC thumbnail alive.
        private InMemoryRandomAccessStream _smtcThumbnailStream;

        // Prevent a slower artwork lookup for an old track from overwriting the
        // SMTC display after the user has already changed tracks.
        private int _smtcDisplayVersion;

        // Queue ─ we maintain two lists so shuffle can be toggled without data loss
        private List<MediaFile> _originalQueue = new();
        private List<MediaFile> _shuffledQueue = new();
        private int _currentIndex = -1;
        private bool _isShuffled;
        private RepeatModeType _repeatMode = RepeatModeType.None;

        // Playback state
        private MediaFile _currentMedia;
        private bool _isPlaying;
        private bool _isLoading;
        private TimeSpan _currentPosition;
        private TimeSpan _totalDuration;
        private double _volume;
        private double _playbackRate = 1.0;
        private bool _disposed;

        // SMTC timeline update timer (fires every ~1 s while playing)
        private Timer _timelineTimer;

        // Drives PositionChanged/CurrentPosition on a steady cadence while playing.
        // MediaPlaybackSession.PositionChanged (see OnPositionChanged) is NOT reliably
        // periodic — with FFmpegInteropX in particular it can fire sparsely or in bursts,
        // which is what made the slider/elapsed-time look jerky and "inaccurate every
        // second". Polling PlaybackSession.Position directly on a fixed UI-thread timer
        // gives a smooth, predictable update rate regardless of how the underlying engine
        // chooses to raise its own event.
        private DispatcherTimer _positionPollTimer;
        private static readonly TimeSpan PositionPollInterval = TimeSpan.FromMilliseconds(200);

        // FFmpegInteropX source currently loaded
        private FFmpegMediaSource _ffmpegSource;

        // Active queue is either original or shuffled
        private List<MediaFile> ActiveQueue => _isShuffled ? _shuffledQueue : _originalQueue;

        // ───────────────────────────────────────────────────────────────────────
        //  Events
        // ───────────────────────────────────────────────────────────────────────

        /// <summary>Fired when the current media changes (null = cleared).</summary>
        public event EventHandler<MediaFile> MediaChanged;

        /// <summary>Fired when play/pause state changes.  Arg = isPlaying.</summary>
        public event EventHandler<bool> PlaybackStateChanged;

        /// <summary>Fired on every position tick (~250 ms).</summary>
        public event EventHandler<TimeSpan> PositionChanged;

        /// <summary>Fired when the natural duration is known for the loaded file.</summary>
        public event EventHandler<TimeSpan> DurationChanged;

        /// <summary>Fired whenever the queue list is mutated.</summary>
        public event EventHandler QueueChanged;

        /// <summary>Fired when a media file fails to load/play. Arg = error description.</summary>
        public event EventHandler<string> MediaFailed;

        /// <summary>Fired when the last item in the queue finishes and RepeatMode is None.</summary>
        public event EventHandler PlaybackCompleted;

        public event PropertyChangedEventHandler PropertyChanged;

        public event EventHandler<double> VolumeChanged;

        // ───────────────────────────────────────────────────────────────────────
        //  Public properties
        // ───────────────────────────────────────────────────────────────────────

        /// <summary>A read-only snapshot of the active queue (original or shuffled).</summary>
        public IReadOnlyList<MediaFile> Queue => ActiveQueue.AsReadOnly();

        public MediaFile CurrentMedia => _currentMedia;
        public int CurrentIndex => _currentIndex;
        public bool IsPlaying => _isPlaying;
        public bool IsLoading => _isLoading;
        public bool IsShuffled => _isShuffled;
        public RepeatModeType RepeatMode => _repeatMode;
        public TimeSpan TotalDuration => _totalDuration;

        public bool CanGoNext
            => ActiveQueue.Count > 0
            && (_currentIndex < ActiveQueue.Count - 1 || _repeatMode != RepeatModeType.None);

        public bool CanGoPrevious
            => ActiveQueue.Count > 0
            && (_currentIndex > 0 || _repeatMode != RepeatModeType.None);

        /// <summary>
        /// Current playback position.  Setting this seeks to the given time.
        /// </summary>
        public TimeSpan CurrentPosition
        {
            get => _currentPosition;
            set => Seek(value);
        }

        public double Volume
        {
            get => _volume;
            set
            {
                _volume = Math.Clamp(value, 0.0, 100.0) / 100.0;
                _player.Volume = Math.Clamp(value, 0.0, 100.0) / 100.0;
                Notify();
            }
        }

        public bool IsMuted
        {
            get => _player.IsMuted;
            set { _player.IsMuted = value; Notify(); }
        }

        public double PlaybackRate
        {
            get => _playbackRate;
            set
            {
                _playbackRate = Math.Clamp(value, 0.25, 4.0);
                _player.PlaybackSession.PlaybackRate = _playbackRate;
                Notify();
            }
        }

        /// <summary>
        /// Exposes the underlying MediaPlayer so XAML <c>MediaPlayerElement</c> can bind to it.
        /// <code>videoElement.SetMediaPlayer(MediaPlayerService.Instance.MediaPlayerInstance);</code>
        /// </summary>
        public MediaPlayer MediaPlayerInstance => _player;

        // ───────────────────────────────────────────────────────────────────────
        //  Constructor
        // ───────────────────────────────────────────────────────────────────────

        private MediaPlayerService(CoreDispatcher ui)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));

            _player = new MediaPlayer
            {
                AudioCategory = MediaPlayerAudioCategory.Media,   // Needed for SMTC + bg audio
                AutoPlay = false,
                Volume = PreferenceUtils.GetVolume()
            };

            HookPlayerEvents();
            SetupSmtc();

            // SMTC timeline update every 1 second
            _timelineTimer = new Timer(
                _ => PushSmtcTimeline(),
                null,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1));

            // Runs on the UI dispatcher already, so PositionChanged/Notify below can fire
            // straight from the tick with no RunOnUI hop. Started/stopped alongside actual
            // playback state (see OnPlaybackStateChanged) so it isn't ticking while paused.
            _positionPollTimer = new DispatcherTimer
            {
                Interval = PositionPollInterval
            };
            _positionPollTimer.Tick += (_, _) => PollPosition();
        }

        /// <summary>Reads the live engine position and republishes it — see <see cref="_positionPollTimer"/>.</summary>
        private void PollPosition()
        {
            if (_player.PlaybackSession.PlaybackState != MediaPlaybackState.Playing)
                return;

            _currentPosition = _player.PlaybackSession.Position;
            PositionChanged?.Invoke(this, _currentPosition);
            Notify(nameof(CurrentPosition));
        }

        // ───────────────────────────────────────────────────────────────────────
        //  Queue management
        // ───────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Replaces the current queue and starts playback at <paramref name="startIndex"/>.
        /// </summary>
        /// <param name="files">New list of media files.</param>
        /// <param name="startIndex">Index to begin playing from.</param>
        /// <param name="autoPlay">Start playing immediately.</param>
        public async Task SetQueueAsync(IEnumerable<MediaFile> files, int startIndex = 0, bool autoPlay = true)
        {
            if (files is null) throw new ArgumentNullException(nameof(files));

            var list = files.ToList();
            if (list.Count == 0) return;

            StopInternal(clearSource: true);

            _originalQueue = list;
            int originalIndex = Math.Clamp(startIndex, 0, list.Count - 1);

            if (_isShuffled)
            {
                _shuffledQueue = BuildShuffledQueue(pinOriginalIndex: originalIndex);
                _currentIndex = 0;
            }
            else
            {
                _currentIndex = originalIndex;
            }

            System.Diagnostics.Debug.WriteLine($"[SetQueueAsync] BEFORE OnQueueChanged: _currentIndex={_currentIndex}");
            OnQueueChanged();
            System.Diagnostics.Debug.WriteLine($"[SetQueueAsync] AFTER OnQueueChanged: _currentIndex={_currentIndex}");

            if (autoPlay)
                await PlayAtIndexAsync(_currentIndex);
        }

        /// <summary>Inserts a file at position 0 (very front) of the queue.</summary>
        public void AddQueueItemFirst(MediaFile file)
        {
            if (file is null) return;

            _originalQueue.Insert(0, file);
            if (_isShuffled) _shuffledQueue.Insert(0, file);

            // Current index shifts by 1 because everything moved forward
            if (_currentIndex >= 0) _currentIndex++;

            OnQueueChanged();
        }

        /// <summary>Inserts a file immediately after the current track ("Play Next").</summary>
        public void PlayNext(MediaFile file)
        {
            if (file is null) return;

            int insertAt = Math.Max(0, _currentIndex + 1);
            _originalQueue.Insert(Math.Min(insertAt, _originalQueue.Count), file);
            if (_isShuffled) _shuffledQueue.Insert(Math.Min(insertAt, _shuffledQueue.Count), file);

            OnQueueChanged();
        }

        /// <summary>Appends a file to the end of the queue.</summary>
        public void AddQueueItemLast(MediaFile file)
        {
            if (file is null) return;

            _originalQueue.Add(file);
            if (_isShuffled) _shuffledQueue.Add(file);

            OnQueueChanged();
        }

        /// <summary>Inserts a file at an arbitrary index in the active queue.</summary>
        public void InsertQueueItem(int index, MediaFile file)
        {
            if (file is null) return;

            index = Math.Clamp(index, 0, ActiveQueue.Count);

            if (_isShuffled)
            {
                _shuffledQueue.Insert(index, file);
                _originalQueue.Add(file);          // order in original does not matter
            }
            else
            {
                _originalQueue.Insert(index, file);
            }

            if (index <= _currentIndex) _currentIndex++;

            OnQueueChanged();
        }

        /// <summary>Removes a specific media file from the active queue.</summary>
        public async Task RemoveQueueItemAsync(MediaFile file)
        {
            int idx = ActiveQueue.IndexOf(file);
            if (idx >= 0) await RemoveQueueItemAtAsync(idx);
        }

        /// <summary>Removes the item at <paramref name="index"/> from the active queue.</summary>
        public async Task RemoveQueueItemAtAsync(int index)
        {
            if (index < 0 || index >= ActiveQueue.Count) return;

            bool wasPlaying = index == _currentIndex;
            var removed = ActiveQueue[index];

            if (_isShuffled)
            {
                _shuffledQueue.RemoveAt(index);
                _originalQueue.Remove(removed);     // remove by reference
            }
            else
            {
                _originalQueue.RemoveAt(index);
                // _shuffledQueue is not in use; leave it stale
            }

            if (index < _currentIndex)
            {
                _currentIndex--;
            }
            else if (wasPlaying)
            {
                _currentIndex = Math.Min(_currentIndex, ActiveQueue.Count - 1);

                if (ActiveQueue.Count == 0)
                    StopInternal(clearSource: true);
                else
                    await PlayAtIndexAsync(_currentIndex);
            }

            OnQueueChanged();
        }


        public async Task RemoveFilesFromQueueAsync(IEnumerable<string> paths)
        {
            if (paths == null)
                return;

            var pathSet = new HashSet<string>(
                paths.Where(p => !string.IsNullOrWhiteSpace(p)),
                StringComparer.OrdinalIgnoreCase);

            if (pathSet.Count == 0)
                return;

            bool deletingCurrent =
                _currentMedia != null &&
                pathSet.Contains(_currentMedia.Path);

            if (ActiveQueue.Count == 0)
                return;

            /*
             * If the currently playing item is being deleted, determine the next
             * surviving item BEFORE modifying the queue.
             */
            MediaFile nextMedia = null;

            if (deletingCurrent)
            {
                int nextIndex = _currentIndex + 1;

                while (nextIndex < ActiveQueue.Count)
                {
                    var candidate = ActiveQueue[nextIndex];

                    if (!pathSet.Contains(candidate.Path))
                    {
                        nextMedia = candidate;
                        break;
                    }

                    nextIndex++;
                }

                /*
                 * The current file may be the last item, so there may be no item
                 * after it. In that case we will clear the queue below.
                 */
            }

            /*
             * Remove from the original queue.
             */
            _originalQueue.RemoveAll(
                item => item != null && pathSet.Contains(item.Path));

            /*
             * Remove from shuffled queue as well.
             */
            _shuffledQueue.RemoveAll(
                item => item != null && pathSet.Contains(item.Path));

            if (deletingCurrent)
            {
                /*
                 * The current LibVLC media must be released before the physical
                 * file is deleted.
                 */
                StopInternal(clearSource: true);

                _currentMedia = null;
                _currentPosition = TimeSpan.Zero;
                _totalDuration = TimeSpan.Zero;
                _currentIndex = -1;

                Notify(nameof(CurrentMedia));
                Notify(nameof(CurrentIndex));
                Notify(nameof(CurrentPosition));
                Notify(nameof(TotalDuration));

                if (nextMedia != null)
                {
                    /*
                     * Find the surviving next item in the now-filtered queue.
                     */
                    int nextIndex = ActiveQueue.IndexOf(nextMedia);

                    if (nextIndex >= 0)
                    {
                        await PlayAtIndexAsync(nextIndex);
                    }
                    else
                    {
                        ClearQueue();
                        return;
                    }
                }
                else
                {
                    ClearQueue();
                    return;
                }
            }
            else
            {
                /*
                 * Current song wasn't deleted.
                 *
                 * Recalculate its index because items before it may have
                 * disappeared.
                 */
                if (_currentMedia != null)
                {
                    _currentIndex = ActiveQueue.IndexOf(_currentMedia);

                    if (_currentIndex < 0)
                        _currentIndex = -1;
                }
            }

            OnQueueChanged();
        }

        /// <summary>Stops playback and removes every item from the queue.</summary>
        public void ClearQueue()
        {
            StopInternal(clearSource: true);
            _originalQueue.Clear();
            _shuffledQueue.Clear();
            _currentIndex = -1;
            _currentMedia = null;

            OnQueueChanged();
            MediaChanged?.Invoke(this, null);
            Notify(nameof(CurrentMedia));
        }

        /// <summary>Moves an item from one position to another within the active queue.</summary>
        public void MoveQueueItem(int from, int to)
        {
            var q = ActiveQueue;
            if (from < 0 || from >= q.Count || to < 0 || to >= q.Count || from == to) return;

            var item = q[from];
            q.RemoveAt(from);
            q.Insert(to, item);

            if (_currentIndex == from) _currentIndex = to;
            else if (from < _currentIndex && to >= _currentIndex) _currentIndex--;
            else if (from > _currentIndex && to <= _currentIndex) _currentIndex++;

            OnQueueChanged();
        }

        /// <summary>
        /// Reorders an item using its MediaFile reference.
        /// This is the preferred API for drag/reorder UIs because it does not
        /// depend on a stale source index after the UI collection changes.
        /// </summary>
        public void MoveQueueItem(MediaFile item, int to)
        {
            if (item == null)
                return;

            var activeQueue = ActiveQueue;
            int from = activeQueue.IndexOf(item);

            if (from < 0)
                return;

            to = MathExtensions.Clamp(to, 0, activeQueue.Count - 1);

            MoveQueueItem(from, to);
        }

        // ───────────────────────────────────────────────────────────────────────
        //  Playback controls
        // ───────────────────────────────────────────────────────────────────────

        /// <summary>Loads and plays the item at the given queue index.</summary>
        public async Task PlayAtIndexAsync(int index)
        {
            if (ActiveQueue.Count == 0 || index < 0 || index >= ActiveQueue.Count) return;
            System.Diagnostics.Debug.WriteLine($"[PlayAtIndexAsync] called with index={index}");
            _currentIndex = index;

            PlayerViewModel.Instance.CurrentIndex = _currentIndex;

            await LoadAndPlayAsync(ActiveQueue[index]);
        }

        /// <summary>
        /// Plays a file.  If it is already in the queue, jumps to it;
        /// otherwise appends it and plays.
        /// </summary>
        public async Task PlayFileAsync(MediaFile file)
        {
            int idx = ActiveQueue.IndexOf(file);
            if (idx >= 0)
                await PlayAtIndexAsync(idx);
            else
            {
                AddQueueItemLast(file);
                await PlayAtIndexAsync(ActiveQueue.Count - 1);
            }
        }

        /// <summary>Toggles between playing and paused.</summary>
        public void TogglePlayPause()
        {
            if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
                Pause();
            else
                Play();
        }

        /// <summary>Resumes playback (no-op if nothing is loaded).</summary>
        public void Play()
        {
            if (_currentMedia is null) return;
            _player.Play();
        }

        /// <summary>Pauses playback.</summary>
        public void Pause()
        {
            _player.Pause();
            _smtc.PlaybackStatus = MediaPlaybackStatus.Paused;
        }

        /// <summary>
        /// Stops playback and resets position to 0.
        /// Pass <c>true</c> to also clear the media source.
        /// </summary>
        public void Stop() => StopInternal(clearSource: false);

        /// <summary>
        /// Advances to the next track.
        /// Respects RepeatModeType: <see cref="RepeatModeType.One"/> replays current;
        /// <see cref="RepeatModeType.All"/> wraps around the queue.
        /// </summary>
        public async Task NextAsync()
        {
            if (ActiveQueue.Count == 0) return;

            if (_repeatMode == RepeatModeType.One)
            {
                await PlayAtIndexAsync(_currentIndex);
                return;
            }

            int next = _currentIndex + 1;

            if (next >= ActiveQueue.Count)
            {
                if (_repeatMode == RepeatModeType.All)
                {
                    if (_isShuffled) ReshuffleQueue();  // fresh shuffle on loop
                    next = 0;
                }
                else
                {
                    StopInternal(clearSource: false);
                    PlaybackCompleted?.Invoke(this, EventArgs.Empty);
                    return;
                }
            }

            await PlayAtIndexAsync(next);
        }

        /// <summary>
        /// Goes to the previous track.
        /// If more than 3 seconds have elapsed, the current track restarts instead.
        /// </summary>
        public async Task PreviousAsync()
        {
            if (ActiveQueue.Count == 0) return;

            if (_player.PlaybackSession.Position.TotalSeconds > 3.0)
            {
                Seek(TimeSpan.Zero);
                return;
            }

            int prev = _currentIndex - 1;

            if (prev < 0)
                prev = _repeatMode == RepeatModeType.All ? ActiveQueue.Count - 1 : 0;

            await PlayAtIndexAsync(prev);
        }

        /// <summary>Seeks to an absolute position, clamped to [0, duration].</summary>
        public void Seek(TimeSpan position)
        {
            if (!_player.PlaybackSession.CanSeek) return;
            var clamped = TimeSpan.FromTicks(
                Math.Clamp(position.Ticks, 0, _totalDuration.Ticks));
            _player.PlaybackSession.Position = clamped;
        }

        /// <summary>Seeks forward (+) or backward (-) by the given number of seconds.</summary>


        /// <summary>
        /// Seeks forward or backward relative to the current playback position.
        /// Positive values seek forward; negative values seek backward.
        /// The resulting position is clamped between zero and the media duration.
        /// </summary>
        public void FastSeek(TimeSpan offset)
        {
            if (!_player.PlaybackSession.CanSeek)
                return;

            TimeSpan currentPosition = _player.PlaybackSession.Position;

            // Calculate the target position and clamp it to the media duration.
            long targetTicks;

            try
            {
                targetTicks = checked(currentPosition.Ticks + offset.Ticks);
            }
            catch (OverflowException)
            {
                targetTicks = offset.Ticks > 0
                    ? long.MaxValue
                    : long.MinValue;
            }

            TimeSpan targetPosition = TimeSpan.FromTicks(
                Math.Clamp(targetTicks, 0L, _totalDuration.Ticks));

            Seek(targetPosition);
        }
          
        public void SeekRelative(double seconds)
            => Seek(_player.PlaybackSession.Position + TimeSpan.FromSeconds(seconds));

        // ───────────────────────────────────────────────────────────────────────
        //  Shuffle & Repeat
        // ───────────────────────────────────────────────────────────────────────

        /// <summary>Toggles shuffle on/off.</summary>
        public void ToggleShuffle()
        {
            _isShuffled = !_isShuffled;

            if (_isShuffled)
            {
                // Pin currently-playing track at the front of the shuffle
                int originalPinIndex = _currentMedia != null
                    ? _originalQueue.IndexOf(_currentMedia)
                    : 0;
                _shuffledQueue = BuildShuffledQueue(pinOriginalIndex: originalPinIndex);
                _currentIndex = 0;   // pinned item is always at 0 in shuffled list
            }
            else
            {
                // Switch back: find current media in original order
                _currentIndex = _currentMedia != null
                    ? _originalQueue.IndexOf(_currentMedia)
                    : 0;
                if (_currentIndex < 0) _currentIndex = 0;
            }

            Notify(nameof(IsShuffled));
            Notify(nameof(Queue));
            QueueChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Sets shuffle explicitly.</summary>
        public void SetShuffle(bool enabled)
        {
            if (_isShuffled != enabled) ToggleShuffle();
        }

        /// <summary>Cycles None → All → One → None.</summary>
        public void CycleRepeatMode()
        { 
            switch (_repeatMode)
            {
                case RepeatModeType.None:
                    SetRepeatMode(RepeatModeType.All);
                        break;
                case RepeatModeType.All:
                    SetRepeatMode(RepeatModeType.One); 
                    break;
                default:
                    SetRepeatMode(RepeatModeType.None);
                    break;

            }

        }

        /// <summary>Sets the repeat mode explicitly.</summary>
        public void SetRepeatMode(RepeatModeType mode)
        {
            _repeatMode = mode;
            Notify(nameof(RepeatMode));
            Notify(nameof(CanGoNext));
            Notify(nameof(CanGoPrevious));
        }

        /// <summary>Sets the volume.</summary>
        public void SetVolume(double value)
        {
            Volume = value;
            PreferenceUtils.SetVolume(value);
        }

        /// <summary>Toggle mute.</summary>
        public void ToggleMute()
        {
            if (_volume == 0)
            {
                Volume = PreferenceUtils.GetVolume();
            }
            else
            {
                Volume = 0;
            }
        }

        /// <summary>Sets playback speed.</summary>
        public void SetPlaybackRate(double value)
        {
            PlaybackRate = value;
        }

        // ───────────────────────────────────────────────────────────────────────
        //  FFmpegInteropX — Load & Play
        // ───────────────────────────────────────────────────────────────────────

        private async Task LoadAndPlayAsync(MediaFile file)
        {
            if (file is null) return;

            SetLoading(true);
            _smtc.PlaybackStatus = MediaPlaybackStatus.Changing;

            // Optimistically update UI with the new track info
            _currentMedia = file;
            _currentPosition = TimeSpan.Zero;
            _totalDuration = file.Duration != default ? file.Duration : TimeSpan.Zero;

            MediaChanged?.Invoke(this, file);
            UpdateSmtcDisplay(file);
            Notify(nameof(CurrentMedia));
            Notify(nameof(CurrentIndex));
            Notify(nameof(CanGoNext));
            Notify(nameof(CanGoPrevious));

            try
            {
                // ── 1. Dispose previous FFmpegMediaSource ──────────────────────
                DisposeFfmpegSource();

                // ── 2. Get StorageFile from path and open a read stream ────────
                //    Requires broadFileSystemAccess in Package.appxmanifest!
                var storageFile = await StorageFile.GetFileFromPathAsync(file.Path);
                var readStream = await storageFile.OpenAsync(FileAccessMode.Read);

                // ── 3. Configure FFmpegInteropX ────────────────────────────────
                var config = new MediaSourceConfig();

                // Optional tweaks (un-comment as needed):
                // config.Video.HardwareDecoderStatus = HardwareDecoderStatus.Auto;
                // config.Audio.DefaultBufferSizeInMs  = 250;
                // config.PassthroughAudioMP3           = true;
                // config.PassthroughAudioAAC           = true;

                // ── 4. Create FFmpegMediaSource ────────────────────────────────
                // FFmpegInteropX 2.x has no CreateFromFileAsync overload — it only
                // exposes CreateFromStreamAsync(IRandomAccessStream, config) and
                // CreateFromUriAsync(string, config). The FFmpegMediaSource takes
                // ownership of readStream and disposes it when itself disposed.
                _ffmpegSource = await FFmpegMediaSource.CreateFromStreamAsync(readStream, config);

                if (_ffmpegSource == null)
                    throw new Exception("FFmpegInteropX Failed to create media source");

                // ── 5. Wrap in a MediaPlaybackItem and hand to MediaPlayer ─────
                var item = _ffmpegSource.CreateMediaPlaybackItem();
                _player.Source = item;

                // ── 6. Start playback ──────────────────────────────────────────
                _player.Play();
            }
            catch (UnauthorizedAccessException ex)
            {
                await HandleLoadError(file, $"Access denied — add broadFileSystemAccess to Package.appxmanifest. ({ex.Message})");
            }
            catch (System.IO.FileNotFoundException)
            {
                await HandleLoadError(file, $"File not found: {file.Path}");
            }
            catch (Exception ex)
            {
                await HandleLoadError(file, ex.Message);
            }
            finally
            {
                SetLoading(false);
            }
        }

        private async Task HandleLoadError(MediaFile file, string reason)
        {
            MediaFailed?.Invoke(this, $"[{file.FileName}] {reason}");
            await Task.Delay(300);    // brief pause so the UI can show the error
            await NextAsync();        // auto-skip broken file
        }

        private void DisposeFfmpegSource()
        {
            try { _ffmpegSource?.Dispose(); } catch { /* ignore */ }
            _ffmpegSource = null;
        }

        // ───────────────────────────────────────────────────────────────────────
        //  MediaPlayer event handlers
        // ───────────────────────────────────────────────────────────────────────

        private void HookPlayerEvents()
        {
            _player.MediaOpened += OnMediaOpened;
            _player.MediaFailed += OnMediaFailed;
            _player.MediaEnded += OnMediaEnded;
            _player.PlaybackSession.PlaybackStateChanged += OnPlaybackStateChanged;
            _player.PlaybackSession.PositionChanged += OnPositionChanged;
            _player.PlaybackSession.NaturalDurationChanged += OnDurationChanged;
            _player.VolumeChanged += OnVolumeChanged;
        }


        private void UnhookPlayerEvents()
        {
            _player.MediaOpened -= OnMediaOpened;
            _player.MediaFailed -= OnMediaFailed;
            _player.MediaEnded -= OnMediaEnded;
            _player.PlaybackSession.PlaybackStateChanged -= OnPlaybackStateChanged;
            _player.PlaybackSession.PositionChanged -= OnPositionChanged;
            _player.PlaybackSession.NaturalDurationChanged -= OnDurationChanged;
            _player.VolumeChanged -= OnVolumeChanged;
        }

        private void OnMediaOpened(MediaPlayer sender, object _)
        {
            RunOnUI(() =>
            {
                _smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                SetLoading(false);
            });
        }

        private void OnDurationChanged(MediaPlaybackSession sender, object _)
        {
            RunOnUI(() =>
            {
                _totalDuration = sender.NaturalDuration;
                DurationChanged?.Invoke(this, _totalDuration);
                Notify(nameof(TotalDuration));
                PushSmtcTimeline();
            });
        }

        private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs e)
        {
            RunOnUI(async () =>
            {
                SetLoading(false);
                MediaFailed?.Invoke(this, e.ErrorMessage);
                await Task.Delay(200);
                await NextAsync();
            });
        }

        private void OnMediaEnded(MediaPlayer sender, object _)
        {
            RunOnUI(async () => await NextAsync());
        }

        private void OnPlaybackStateChanged(MediaPlaybackSession sender, object _)
        {
            RunOnUI(() =>
            {
                _isPlaying = sender.PlaybackState == MediaPlaybackState.Playing; 

                switch (sender.PlaybackState)
                {
                    case MediaPlaybackState.Playing:
                        _smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                        break;
                    case MediaPlaybackState.Paused:
                        _smtc.PlaybackStatus = MediaPlaybackStatus.Paused;
                        break;
                    case MediaPlaybackState.None:
                        _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
                        break;
                    default:
                        _smtc.PlaybackStatus = MediaPlaybackStatus.Paused;
                        break;

                }

                PlaybackStateChanged?.Invoke(this, _isPlaying);
                Notify(nameof(IsPlaying));

                if (_isPlaying)
                    _positionPollTimer.Start();
                else
                    _positionPollTimer.Stop();
            });
        }

        private void OnPositionChanged(MediaPlaybackSession sender, object _)
        {
            // Called on a background thread — update state, then notify on UI thread
            _currentPosition = sender.Position;
            RunOnUI(() =>
            {
                PositionChanged?.Invoke(this, _currentPosition);
                Notify(nameof(CurrentPosition));
            });
        }


        private void OnVolumeChanged(MediaPlayer sender, object _)
        {
            RunOnUI(() =>
            {
                _volume = sender.Volume;
                VolumeChanged?.Invoke(this, _volume);
                Notify(nameof(Volume));
            });
        }

        // ───────────────────────────────────────────────────────────────────────
        //  System Media Transport Controls  (notification + lock-screen + headset)
        // ───────────────────────────────────────────────────────────────────────

        private void SetupSmtc()
        {
            _smtc = _player.SystemMediaTransportControls;

            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsNextEnabled = true;
            _smtc.IsPreviousEnabled = true;
            _smtc.IsStopEnabled = true;
            _smtc.IsFastForwardEnabled = true;
            _smtc.IsRewindEnabled = true;
            //_smtc.IsPlaybackRateEnabled = true;
            //_smtc.IsShuffleEnabled = true;
            //_smtc.IsRepeatEnabled = true;

            _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;

            _smtc.ButtonPressed += OnSmtcButton;
            _smtc.PlaybackRateChangeRequested += OnSmtcRateChange;
            //_smtc.PositionChangeRequested += OnSmtcSeek;
            _smtc.ShuffleEnabledChangeRequested += OnSmtcShuffle;
            _smtc.AutoRepeatModeChangeRequested += OnSmtcRepeat;
        }

        private void OnSmtcButton(SystemMediaTransportControls _,
            SystemMediaTransportControlsButtonPressedEventArgs e)
        {
            _ui.TryEnqueue(async () =>
            {
                switch (e.Button)
                {
                    case SystemMediaTransportControlsButton.Play: Play(); break;
                    case SystemMediaTransportControlsButton.Pause: Pause(); break;
                    case SystemMediaTransportControlsButton.Stop: Stop(); break;
                    case SystemMediaTransportControlsButton.Next: await NextAsync(); break;
                    case SystemMediaTransportControlsButton.Previous: await PreviousAsync(); break;
                    case SystemMediaTransportControlsButton.FastForward: SeekRelative(10); break;
                    case SystemMediaTransportControlsButton.Rewind: SeekRelative(-10); break;
                }
            });
        }

        private void OnSmtcRateChange(SystemMediaTransportControls _,
            PlaybackRateChangeRequestedEventArgs e)
            => _ui.TryEnqueue(() => PlaybackRate = e.RequestedPlaybackRate);

        private void OnSmtcSeek(SystemMediaTransportControls _,
            PlaybackPositionChangeRequestedEventArgs e)
            => _ui.TryEnqueue(() => Seek(e.RequestedPlaybackPosition));

        private void OnSmtcShuffle(SystemMediaTransportControls _,
            ShuffleEnabledChangeRequestedEventArgs e)
            => _ui.TryEnqueue(() => SetShuffle(e.RequestedShuffleEnabled));

        private void OnSmtcRepeat(SystemMediaTransportControls _,
            AutoRepeatModeChangeRequestedEventArgs e)
        {
            _ui.TryEnqueue(() => {
                switch (e.RequestedAutoRepeatMode)
                {
                    case MediaPlaybackAutoRepeatMode.Track:
                        SetRepeatMode(RepeatModeType.One);
                        break;
                    case MediaPlaybackAutoRepeatMode.List:
                        SetRepeatMode(RepeatModeType.All);
                        break;
                    default:
                        SetRepeatMode(RepeatModeType.None);
                        break;
                }
            });

            
        }

        /// <summary>
        /// Updates the SMTC notification card (title, artist, thumbnail).
        /// </summary>
        private void UpdateSmtcDisplay(MediaFile file)
        {
            if (file is null || _smtc is null)
                return;

            int displayVersion = Interlocked.Increment(ref _smtcDisplayVersion);

            _ui.TryEnqueue(async () =>
            {
                try
                {
                    var upd = _smtc.DisplayUpdater;

                    upd.ClearAll();

                    if (file.Type == MediaType.Audio)
                    {
                        upd.Type = MediaPlaybackType.Music;
                        upd.MusicProperties.Title =
                            string.IsNullOrWhiteSpace(file.Title)
                                ? file.FileName
                                : file.Title;
                        upd.MusicProperties.Artist = file.Artist ?? string.Empty;
                        upd.MusicProperties.AlbumTitle = file.Album ?? string.Empty;
                    }
                    else
                    {
                        upd.Type = MediaPlaybackType.Video;
                        upd.VideoProperties.Title =
                            string.IsNullOrWhiteSpace(file.Title)
                                ? file.FileName
                                : file.Title;
                        upd.VideoProperties.Subtitle = "Video";
                    }

                    /*
                     * The player UI already has a single artwork/cache pipeline.
                     * Use that pipeline here too:
                     *
                     *   1. MediaCacheManager -> memory/disk cache
                     *   2. If not cached, SongThumbnailRequest /
                     *      VideoThumbnailRequest populates MediaCacheManager
                     *
                     * We deliberately do NOT call StorageFile.GetThumbnailAsync()
                     * from the media service anymore.
                     */
                    MediaArtwork artwork = await LoadArtworkForSmtcAsync(file);

                    // Track changed while the artwork was loading.
                    if (displayVersion != Volatile.Read(ref _smtcDisplayVersion) ||
                        !ReferenceEquals(file, _currentMedia))
                    {
                        return;
                    }

                    if (artwork?.ImageBytes != null && artwork.ImageBytes.Length > 0)
                    {
                        var stream = new InMemoryRandomAccessStream();

                        await stream.WriteAsync(artwork.ImageBytes.AsBuffer());
                        stream.Seek(0);

                        // Keep the stream alive because SMTC may consume the
                        // RandomAccessStreamReference after Update() returns.
                        var previousStream = _smtcThumbnailStream;
                        _smtcThumbnailStream = stream;

                        upd.Thumbnail =
                            RandomAccessStreamReference.CreateFromStream(stream);

                        upd.Update();

                        try
                        {
                            previousStream?.Dispose();
                        }
                        catch
                        {
                            // Ignore old thumbnail stream disposal errors.
                        }

                        System.Diagnostics.Debug.WriteLine(
                            $"[SMTC] Artwork updated for: {file.FileName}");
                    }
                    else
                    {
                        // Metadata should still appear even when no cached artwork
                        // is available.
                        upd.Update();

                        System.Diagnostics.Debug.WriteLine(
                            $"[SMTC] No cached artwork available for: {file.FileName}");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[SMTC] Failed to update display: {ex}");
                }
            });
        }

        /// <summary>
        /// Gets artwork for the Windows media notification / lock screen.
        ///
        /// First reads MediaCacheManager. If the item has not been cached yet,
        /// the existing thumbnail request classes create/populate the same cache.
        /// </summary>
        private async Task<MediaArtwork> LoadArtworkForSmtcAsync(MediaFile file)
        {
            try
            {
                var cache = MediaCacheManager.Instance;

                if (file.Type == MediaType.Audio)
                {
                    string albumId = GetMediaId(
                        file,
                        "AlbumId",
                        "AlbumID",
                        "AlbumKey",
                        "AlbumGuid");

                    if (!string.IsNullOrWhiteSpace(albumId))
                    {
                        var cached = await cache.LoadAlbumArtworkAsync(albumId);
                        if (cached != null)
                            return cached;

                        // Cache miss: use the normal song thumbnail pipeline.
                        var request = new SongThumbnailRequest(albumId, file.Path);
                        return await request.LoadAsync();
                    }

                    // Some MediaFile versions expose only a generic Id.
                    string mediaId = GetMediaId(
                        file,
                        "Id",
                        "ID",
                        "MediaId",
                        "MediaID");

                    if (!string.IsNullOrWhiteSpace(mediaId))
                    {
                        var cached = await cache.LoadAlbumArtworkAsync(mediaId);
                        if (cached != null)
                            return cached;

                        var request = new SongThumbnailRequest(mediaId, file.Path);
                        return await request.LoadAsync();
                    }
                }
                else
                {
                    string videoId = GetMediaId(
                        file,
                        "VideoId",
                        "VideoID",
                        "Id",
                        "ID",
                        "MediaId",
                        "MediaID");

                    if (!string.IsNullOrWhiteSpace(videoId))
                    {
                        var cached = await cache.LoadVideoArtworkAsync(videoId);
                        if (cached != null)
                            return cached;

                        var request = new VideoThumbnailRequest(videoId, file.Path);
                        return await request.LoadAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[SMTC] Artwork lookup failed: {ex}");
            }

            return null;
        }

        /// <summary>
        /// Reads a cache identifier from the MediaFile without assuming one
        /// particular MediaFile implementation.
        /// </summary>
        private static string GetMediaId(MediaFile file, params string[] propertyNames)
        {
            if (file is null || propertyNames is null || propertyNames.Length == 0)
                return null;

            Type type = file.GetType();

            foreach (string propertyName in propertyNames)
            {
                PropertyInfo property = type.GetProperty(
                    propertyName,
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.IgnoreCase);

                if (property == null)
                    continue;

                object value = property.GetValue(file);

                if (value == null)
                    continue;

                string result = value.ToString();

                if (!string.IsNullOrWhiteSpace(result))
                    return result;
            }

            return null;
        }

        /// <summary>Pushes current position + duration to the SMTC timeline scrubber.</summary>
        private void PushSmtcTimeline()
        {
            try
            {
                if (_smtc is null || _currentMedia is null) return;

                var tl = new SystemMediaTransportControlsTimelineProperties
                {
                    StartTime = TimeSpan.Zero,
                    MinSeekTime = TimeSpan.Zero,
                    EndTime = _totalDuration,
                    MaxSeekTime = _totalDuration,
                    Position = _currentPosition
                };
                _smtc.UpdateTimelineProperties(tl);
            }
            catch { /* ignore — SMTC not always available */ }
        }

        // ───────────────────────────────────────────────────────────────────────
        //  Private helpers
        // ───────────────────────────────────────────────────────────────────────

        private void StopInternal(bool clearSource)
        {
            _player.Pause();

            if (_player.PlaybackSession.CanSeek)
                _player.PlaybackSession.Position = TimeSpan.Zero;

            _isPlaying = false;
            _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            PlaybackStateChanged?.Invoke(this, false);
            Notify(nameof(IsPlaying));

            if (clearSource)
            {
                _player.Source = null;
                DisposeFfmpegSource();
            }
        }

        private void SetLoading(bool value)
        {
            _isLoading = value;
            RunOnUI(() => Notify(nameof(IsLoading)));
        }

        private void OnQueueChanged()
        {
            PlayerViewModel.Instance.ReplaceQueue(_isShuffled ? _shuffledQueue : _originalQueue);
            Notify(nameof(Queue));
            Notify(nameof(CanGoNext));
            Notify(nameof(CanGoPrevious));
            QueueChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Fisher-Yates shuffle.  Pins <paramref name="pinOriginalIndex"/> at index 0.</summary>
        private List<MediaFile> BuildShuffledQueue(int pinOriginalIndex = -1)
        {
            var shuffled = new List<MediaFile>(_originalQueue);
            MediaFile pinned = pinOriginalIndex >= 0 && pinOriginalIndex < _originalQueue.Count
                ? _originalQueue[pinOriginalIndex]
                : null;

            var rng = new Random();
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            }

            if (pinned != null)
            {
                shuffled.Remove(pinned);
                shuffled.Insert(0, pinned);
            }

            return shuffled;
        }

        private void ReshuffleQueue()
        {
            _shuffledQueue = BuildShuffledQueue(pinOriginalIndex: -1);
        }

        private void RunOnUI(Action action)
        {
            if (_ui.HasThreadAccess) action();
            else _ui.TryEnqueue(() => action());
        }

        private void Notify([CallerMemberName] string prop = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));

        // ───────────────────────────────────────────────────────────────────────
        //  IDisposable
        // ───────────────────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _timelineTimer?.Dispose();
            _timelineTimer = null;

            _positionPollTimer?.Stop();
            _positionPollTimer = null;

            UnhookPlayerEvents();

            _smtc.ButtonPressed -= OnSmtcButton;
            _smtc.PlaybackRateChangeRequested -= OnSmtcRateChange;
            //_smtc.PositionChangeRequested -= OnSmtcSeek;
            _smtc.ShuffleEnabledChangeRequested -= OnSmtcShuffle;
            _smtc.AutoRepeatModeChangeRequested -= OnSmtcRepeat;

            try
            {
                Interlocked.Increment(ref _smtcDisplayVersion);
                _smtcThumbnailStream?.Dispose();
            }
            catch
            {
                // Ignore thumbnail stream disposal errors.
            }

            _smtcThumbnailStream = null;

            DisposeFfmpegSource();
            _player.Dispose();
        }
    }
}