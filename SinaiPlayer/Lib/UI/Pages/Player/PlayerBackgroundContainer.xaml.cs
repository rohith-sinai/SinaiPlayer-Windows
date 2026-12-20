using SinaiPlayer.Lib.Helpers; 
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.Services.Requests;
using SinaiPlayer.Lib.Services.Rest;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.UI.Pages.Player
{
    public sealed partial class PlayerBackgroundContainer : UserControl
    {
        private static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
            nameof(IsExpanded), typeof(bool), typeof(PlayerBackgroundContainer),
            new PropertyMetadata(false, OnIsExpandedChanged));

        public bool IsExpanded
        {
            get => (bool)GetValue(IsExpandedProperty);
            set => SetValue(IsExpandedProperty, value);
        }

        private MediaPlayerService Player => MediaPlayerService.Instance;
        private PlayerViewModel VM => PlayerViewModel.Instance;

        public PlayerBackgroundContainer()
        {
            InitializeComponent();

            Loaded += NowPlayingPage_Loaded;
            Unloaded += NowPlayingPage_UnLoaded;

            RefreshUI();
        }

        //////////////////////////////
        // INITIALIZERS
        /////////////////////////////

        private void NowPlayingPage_Loaded(object sender, RoutedEventArgs e)
        {
            VM.PropertyChanged += VM_PropertyChanged;
        }

        private void NowPlayingPage_UnLoaded(object sender, RoutedEventArgs args)
        {
            VM.PropertyChanged -= VM_PropertyChanged;
        }

        private async void VM_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VM.CurrentItem) ||
                e.PropertyName == nameof(VM.CurrentIndex))
            {
                RefreshUI();
            }
        }


        private async void RefreshUI()
        {
            var Current = VM.CurrentItem;

            if (Current == null)
                return;

            // New track -> start un-zoomed.
            ResetZoom();

            await Current.EnsureArtworkLoadedAsync();

            if (Current.IsVideo)
                LoadVideo();
            else
            {
                LoadSongArtwork();

                if (PreferenceUtils.GetIsEnabledNowPlayingSlideshow())
                {
                    await EnsureArtistArtworksLoadedAsync();
                }
            }
        }

        private void LoadSongArtwork()
        {
            VideoPlayerView.Opacity = 0.0;
            VideoPlayerView.IsHitTestVisible = false;
            VideoPlayerView.SetMediaPlayer(null);
            Overlay.Opacity = 0.3;

            var Current = VM.CurrentItem;

            if (Current == null)
                return;

            BackgroundArtworkImage.Visibility = Visibility.Visible;

            var brush = new AcrylicBrush();
            brush.TintColor = Current.Palette;
            brush.TintOpacity = 0.3;
            brush.FallbackColor = Colors.Black;

            BackgroundArtworkPalette.Fill = brush;


            BackgroundArtworkImage.Source = Current.Image;
            BackgroundArtworkPalette.Visibility = Visibility.Visible;
        }

        private void LoadVideo()
        {
            var Current = VM.CurrentItem;

            if (Current == null)
                return;

            SlideshowContainer.Visibility = Visibility.Collapsed;
            BackgroundArtworkImage.Visibility = Visibility.Collapsed;
            BackgroundArtworkPalette.Visibility = Visibility.Collapsed;
            VideoPlayerView.Opacity = 1.0;
            VideoPlayerView.IsHitTestVisible = true;
            AttachVideoView();
            Overlay.Opacity = 0;
            VideoPlayerOverlayRectangle.Fill = new SolidColorBrush { Color = Current.Palette };
        }

        private void AttachVideoView()
        {
            if (VideoPlayerView.Opacity <= 0.0)
                return;

            try
            {
                // The service owns the single MediaPlayer (FFmpegInteropX feeds it); the element
                // only renders its video frames.
                if (!ReferenceEquals(VideoPlayerView.MediaPlayer, Player.MediaPlayerInstance))
                    VideoPlayerView.SetMediaPlayer(Player.MediaPlayerInstance);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("PlayerBackgroundContainer AttachVideoView failed: " + ex);
            }
        }

        private void VideoPlayerView_Loaded(object sender, RoutedEventArgs e)
        {
            if (VM.CurrentItem?.IsVideo == true)
                AttachVideoView();
        }

        private void VideoPlayerView_Unloaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Detach only this element. Playback keeps running in the service's MediaPlayer.
                VideoPlayerView.SetMediaPlayer(null);
            }
            catch
            {
            }
        }

        public ObservableCollection<MediaArtwork> ArtistArtworks = new ObservableCollection<MediaArtwork>();
        public async Task EnsureArtistArtworksLoadedAsync()
        {

            SlideshowContainer.Visibility = Visibility.Collapsed;
            ArtistArtworks.Clear();

            var Current = VM.CurrentItem;

            if (Current == null)
                return;

            if (Current.IsVideo)
                return;

            try
            {
                // Only the slideshow pictures are needed here (fanart + wide thumb).
                var details = await TheAudioDbService.Instance.GetArtistAsync(
                    Current.Item.ArtistId, Current.Item.Artist, AudioDbImages.Slideshow);

                // The track may have changed while we were waiting.
                if (VM.CurrentItem != Current)
                    return;

                var results = details?.Artworks ?? new List<MediaArtwork>();
                results.Shuffle();
                ArtistArtworks = new ObservableCollection<MediaArtwork>(results);

                SlideshowContainer.Items = ArtistArtworks;
            }
            finally
            {
                SlideshowContainer.Visibility = ArtistArtworks.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        //////////////////////////////
        // VIDEO ZOOM / PAN
        //
        // MediaPlayerElement renders through the XAML composition pipeline (not a SwapChainPanel),
        // so a plain CompositeTransform scales the picture. VideoZoomHost clips it to the container.
        /////////////////////////////

        private const double MinZoom = 1.0;
        private const double MaxZoom = 5.0;

        // Each mouse-wheel notch (delta 120) multiplies the zoom by this.
        private const double WheelZoomPerNotch = 1.1;

        // Step used by Ctrl +/- (and the flyout's Zoom in / Zoom out items).
        public const double KeyboardZoomStep = 1.25;

        private double _zoom = 1.0;
        private bool _isPanning;
        private Point _lastPanPoint;

        /// <summary>Raised whenever the zoom factor changes (1.0 = no zoom).</summary>
        public event EventHandler<double> ZoomChanged;

        public double ZoomFactor => _zoom;

        /// <summary>Zoom only makes sense for video; album-art / slideshow backgrounds ignore it.</summary>
        public bool CanZoom => VM.CurrentItem?.IsVideo == true;

        /// <summary>
        /// Sets the zoom factor. <paramref name="anchor"/> is a point in VideoZoomHost coordinates
        /// that stays visually fixed while zooming (e.g. the mouse cursor); defaults to the center.
        /// </summary>
        public void SetZoom(double zoom, Point? anchor = null)
        {
            if (!CanZoom)
                zoom = MinZoom;

            zoom = Math.Clamp(zoom, MinZoom, MaxZoom);

            if (Math.Abs(zoom - _zoom) < 0.0001)
                return;

            double w = VideoZoomHost.ActualWidth;
            double h = VideoZoomHost.ActualHeight;
            var a = anchor ?? new Point(w / 2, h / 2);

            // screen = scale * content + translate. Keep the content under the anchor stationary:
            //   t' = a - (s'/s) * (a - t)
            double ratio = zoom / _zoom;
            double tx = a.X - ratio * (a.X - VideoZoomTransform.TranslateX);
            double ty = a.Y - ratio * (a.Y - VideoZoomTransform.TranslateY);

            _zoom = zoom;
            ApplyZoomTransform(tx, ty);

            ZoomChanged?.Invoke(this, _zoom);
        }

        public void ZoomBy(double factor, Point? anchor = null) => SetZoom(_zoom * factor, anchor);

        public void ResetZoom()
        {
            bool changed = Math.Abs(_zoom - MinZoom) > 0.0001;

            _zoom = MinZoom;
            ApplyZoomTransform(0, 0);

            if (changed)
                ZoomChanged?.Invoke(this, _zoom);
        }

        /// <summary>Ctrl + mouse wheel. Returns true if the event was consumed.</summary>
        public bool HandlePointerWheel(PointerRoutedEventArgs e)
        {
            if (!CanZoom)
                return false;

            if (!e.KeyModifiers.HasFlag(Windows.System.VirtualKeyModifiers.Control))
                return false;

            var point = e.GetCurrentPoint(VideoZoomHost);
            int delta = point.Properties.MouseWheelDelta;

            if (delta == 0)
                return false;

            ZoomBy(Math.Pow(WheelZoomPerNotch, delta / 120.0), point.Position);
            return true;
        }

        /// <summary>Starts a drag-to-pan gesture (only while zoomed in). Returns true if it started.</summary>
        public bool TryBeginPan(PointerRoutedEventArgs e)
        {
            if (!CanZoom || _zoom <= MinZoom || IsExpanded)
                return false;

            var point = e.GetCurrentPoint(VideoZoomHost);

            if (point.PointerDevice.PointerDeviceType == Windows.Devices.Input.PointerDeviceType.Mouse &&
                !point.Properties.IsLeftButtonPressed)
                return false;

            _isPanning = true;
            _lastPanPoint = point.Position;
            return true;
        }

        public void UpdatePan(PointerRoutedEventArgs e)
        {
            if (!_isPanning)
                return;

            var pos = e.GetCurrentPoint(VideoZoomHost).Position;

            ApplyZoomTransform(
                VideoZoomTransform.TranslateX + (pos.X - _lastPanPoint.X),
                VideoZoomTransform.TranslateY + (pos.Y - _lastPanPoint.Y));

            _lastPanPoint = pos;
        }

        /// <summary>Ends a pan gesture. Returns true if one was in progress.</summary>
        public bool EndPan()
        {
            bool was = _isPanning;
            _isPanning = false;
            return was;
        }

        // Applies the current zoom plus a translation, clamped so the video always covers the viewport
        // (no black gaps appear at the edges when zoomed in).
        private void ApplyZoomTransform(double tx, double ty)
        {
            double w = VideoZoomHost.ActualWidth;
            double h = VideoZoomHost.ActualHeight;

            double minX = Math.Min(0, w - w * _zoom);
            double minY = Math.Min(0, h - h * _zoom);

            VideoZoomTransform.ScaleX = _zoom;
            VideoZoomTransform.ScaleY = _zoom;
            VideoZoomTransform.TranslateX = _zoom <= MinZoom ? 0 : Math.Clamp(tx, minX, 0);
            VideoZoomTransform.TranslateY = _zoom <= MinZoom ? 0 : Math.Clamp(ty, minY, 0);
        }

        private void VideoZoomHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            VideoZoomHost.Clip = new RectangleGeometry
            {
                Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height)
            };

            // Re-clamp the translation for the new size (window resize / full-screen toggle).
            ApplyZoomTransform(VideoZoomTransform.TranslateX, VideoZoomTransform.TranslateY);
        }

        public void TriggerInactivityAnimation()
        {
            FadeOutStoryboard.Begin();
        }

        public void ResetState()
        {
            // Stop wherever the fade-out currently is and ease back in from that value
            // rather than jumping straight to 0.4 opacity.
            FadeOutStoryboard.Stop();
            FadingContainer.Visibility = Visibility.Visible;
            FadeInStoryboard.Begin();
        }

        private void FadeOutStoryboard_Completed(object sender, object e)
        {
            FadingContainer.Visibility = Visibility.Collapsed;
        }

        private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PlayerBackgroundContainer)d;

            bool isExpanded = (bool)e.NewValue;

            control.SlideshowContainer.IsExpanded = isExpanded;

            control.AnimateExpandedOverlay(isExpanded);
        }

        private void AnimateExpandedOverlay(bool isExpanded)
        {
            var Current = VM.CurrentItem;
            if (Current.IsVideo)
            {
                var anim1 = new DoubleAnimation
                {
                    From = VideoPlayerOverlayRectangle.Opacity,
                    To = isExpanded ? 0.8 : 0.0,
                    Duration = new Duration(TimeSpan.FromSeconds(0.1)),
                    EnableDependentAnimation = true,
                };

                Storyboard.SetTarget(anim1, VideoPlayerOverlayRectangle);
                Storyboard.SetTargetProperty(anim1, nameof(Opacity));

                var anim2 = new DoubleAnimation
                {
                    From = VideoPlayerExpandedAcrylicRectangle.Opacity,
                    To = isExpanded ? 1.0 : 0.0,
                    Duration = new Duration(TimeSpan.FromSeconds(0.1)),
                    EnableDependentAnimation = true,
                };

                Storyboard.SetTarget(anim2, VideoPlayerExpandedAcrylicRectangle);
                Storyboard.SetTargetProperty(anim2, nameof(Opacity));

                var storyboard1 = new Storyboard();
                storyboard1.Children.Add(anim1);
                storyboard1.Children.Add(anim2);

                storyboard1.Begin();
            }

            double from = ExpandedOverlay.Opacity;
            double to = isExpanded ? 0.6 : 0.0;

            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(TimeSpan.FromSeconds(0.1)),
                EnableDependentAnimation = true,
            };

            Storyboard.SetTarget(animation, ExpandedOverlay);
            Storyboard.SetTargetProperty(animation, nameof(Opacity));

            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);

            storyboard.Begin();

        }
    }
}