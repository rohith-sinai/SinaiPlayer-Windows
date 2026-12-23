using Newtonsoft.Json;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI;
using Windows.UI.Xaml.Media.Imaging;

namespace SinaiPlayer.Lib.Utils
{
    /// <summary>
    /// Disk + memory cache for artwork and metadata.
    ///
    /// MediaCache/
    ///   artists/{id}/
    ///       response.json                    TheAudioDbService artist response
    ///       images/
    ///           thumb/thumb.jpeg             artist picture
    ///           thumb/thumb_palette.json
    ///           1.jpeg  1.json               fan art / slideshow images (1.json = palette)
    ///           2.jpeg  2.json
    ///           ...
    ///   albums/{id}/
    ///       response.json                    TheAudioDbService album response
    ///       thumb/thumb.jpeg                 album cover
    ///       thumb/thumb_palette.json
    ///   playlists/{id}/
    ///       bio.txt                          user written description
    ///       thumb/thumb.jpeg                 user selected photo
    ///       thumb/thumb_palette.json
    ///   Videos/{id}/
    ///       thumbnail.jpg  palette.json      (unchanged)
    ///
    /// Notes
    ///   * Reads never create folders - only writes do.
    ///   * Files are named *.jpeg, but the bytes are stored exactly as received (a png stays a png);
    ///     the image decoder detects the real format.
    ///   * Old layout (cover.jpg + palette.json, profile.json) is moved into the new layout the
    ///     first time it is read. Old Images/*.jpg and Extras/ files are ignored (ClearAllAsync removes them).
    /// </summary>
    class MediaCacheManager
    {
        public static MediaCacheManager Instance { get; } = new MediaCacheManager();

        private MediaCacheManager()
        {
        }

        // ---- names ----
        private const string RootName = "MediaCache";
        private const string ArtistsName = "artists";
        private const string AlbumsName = "albums";
        private const string PlaylistsName = "playlists";
        private const string VideosName = "Videos";

        private const string ImagesName = "images";
        private const string ThumbName = "thumb";

        private const string ImageExt = ".jpeg";
        private const string ThumbImageFile = "thumb" + ImageExt;
        private const string ThumbPaletteFile = "thumb_palette.json";
        private const string ResponseFile = "response.json";
        private const string BioFile = "bio.txt";

        // old layout
        private const string LegacyCoverFile = "cover.jpg";
        private const string LegacyPaletteFile = "palette.json";
        private const string LegacyProfileFile = "profile.json";

        // ---- memory caches ----
        private readonly ConcurrentDictionary<string, MediaArtwork> memoryCache =
            new ConcurrentDictionary<string, MediaArtwork>();

        private readonly ConcurrentDictionary<string, List<MediaArtwork>> slideshowMemoryCache =
            new ConcurrentDictionary<string, List<MediaArtwork>>();

        private static string ArtistKey(string id) => "artist_" + id;
        private static string ArtistImagePrefix(string id) => "artist_" + id + "_img_";
        private static string AlbumKey(string id) => "album_" + id;
        private static string PlaylistKey(string id) => "playlist_" + id;
        private static string VideoKey(string id) => "video_" + id;

        // =====================================================================
        // FOLDERS
        // =====================================================================

        private StorageFolder RootFolder => ApplicationData.Current.LocalCacheFolder;

        // Walks LocalCacheFolder/seg1/seg2/... create = true makes missing folders (for writes);
        // create = false returns null if any folder is missing (for reads, so nothing is created).
        private async Task<StorageFolder> OpenFolderAsync(bool create, params string[] path)
        {
            StorageFolder current = RootFolder;

            foreach (string segment in path)
            {
                if (create)
                {
                    current = await current.CreateFolderAsync(segment, CreationCollisionOption.OpenIfExists);
                }
                else
                {
                    current = (await current.TryGetItemAsync(segment)) as StorageFolder;

                    if (current == null)
                        return null;
                }
            }

            return current;
        }

        private static string[] BuildPath(string kind, string id, params string[] more)
        {
            var path = new List<string> { RootName, kind, id };
            path.AddRange(more);
            return path.ToArray();
        }

        private static string[] ArtistPath(string id, params string[] more) => BuildPath(ArtistsName, id, more);
        private static string[] AlbumPath(string id, params string[] more) => BuildPath(AlbumsName, id, more);
        private static string[] PlaylistPath(string id, params string[] more) => BuildPath(PlaylistsName, id, more);
        private static string[] VideoPath(string id, params string[] more) => BuildPath(VideosName, id, more);

        // =====================================================================
        // BITMAP
        // =====================================================================

        public async Task<BitmapImage> BitmapFromStreamAsync(IRandomAccessStream stream)
        {
            BitmapImage image = new BitmapImage();

            stream.Seek(0);

            await image.SetSourceAsync(stream);

            return image;
        }

        // =====================================================================
        // GENERIC FILE HELPERS
        // =====================================================================

        // Every file operation on a folder takes that folder's lock, so two callers never write the
        // same file at once, and a reader never sees a half written image/palette pair.
        // A fixed set of locks (picked by folder path) keeps memory bounded however many folders exist.
        private static readonly SemaphoreSlim[] FolderLocks =
            Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

        private static SemaphoreSlim LockFor(StorageFolder folder)
        {
            int hash = (folder.Path ?? string.Empty).ToLowerInvariant().GetHashCode() & 0x7fffffff;
            return FolderLocks[hash % FolderLocks.Length];
        }

        private static async Task<T> LockedAsync<T>(StorageFolder folder, Func<Task<T>> action)
        {
            SemaphoreSlim gate = LockFor(folder);

            await gate.WaitAsync();
            try
            {
                return await action();
            }
            finally
            {
                gate.Release();
            }
        }

        // 0x80070020 = sharing violation, 0x80070021 = lock violation. Usually something else
        // (antivirus, search indexer, a reader that has not closed yet) holds the file for a moment.
        private static bool IsFileInUse(Exception e)
        {
            uint hr = unchecked((uint)e.HResult);
            return hr == 0x80070020u || hr == 0x80070021u;
        }

        private static async Task<T> WithRetryAsync<T>(Func<Task<T>> action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return await action();
                }
                catch (Exception e) when (attempt < 4 && IsFileInUse(e))
                {
                    await Task.Delay(100 * (attempt + 1));
                }
            }
        }

        // Writes "<imageFile>" and "<paletteFile>" side by side.
        private async Task WriteArtworkAsync(
            StorageFolder folder, string imageFile, string paletteFile, MediaArtwork artwork)
        {
            if (folder == null || artwork == null || artwork.ImageBytes == null)
                return;

            await LockedAsync(folder, () => WithRetryAsync(async () =>
            {
                StorageFile image = await folder.CreateFileAsync(imageFile, CreationCollisionOption.ReplaceExisting);

                await FileIO.WriteBytesAsync(image, artwork.ImageBytes);

                var model = new PaletteCacheModel
                {
                    A = artwork.Palette.A,
                    R = artwork.Palette.R,
                    G = artwork.Palette.G,
                    B = artwork.Palette.B
                };

                StorageFile palette = await folder.CreateFileAsync(paletteFile, CreationCollisionOption.ReplaceExisting);

                await FileIO.WriteTextAsync(palette, JsonConvert.SerializeObject(model));

                return true;
            }));
        }

        // Returns null when either file is missing or unreadable.
        private async Task<MediaArtwork> ReadArtworkAsync(StorageFolder folder, string imageFile, string paletteFile)
        {
            if (folder == null)
                return null;

            try
            {
                // Only the file reads happen under the lock; decoding the bitmap happens after.
                var (buffer, paletteJson) = await LockedAsync(folder, () => WithRetryAsync(async () =>
                {
                    IStorageItem imageItem = await folder.TryGetItemAsync(imageFile);
                    IStorageItem paletteItem = await folder.TryGetItemAsync(paletteFile);

                    if (!(imageItem is StorageFile image) || !(paletteItem is StorageFile palette))
                        return ((IBuffer)null, (string)null);

                    return (await FileIO.ReadBufferAsync(image), await FileIO.ReadTextAsync(palette));
                }));

                if (buffer == null || string.IsNullOrWhiteSpace(paletteJson))
                    return null;

                byte[] bytes = new byte[buffer.Length];
                DataReader.FromBuffer(buffer).ReadBytes(bytes);

                var model = JsonConvert.DeserializeObject<PaletteCacheModel>(paletteJson);

                var stream = new InMemoryRandomAccessStream();
                await stream.WriteAsync(buffer);
                stream.Seek(0);

                BitmapImage bitmap = await BitmapFromStreamAsync(stream);

                return new MediaArtwork
                {
                    Image = bitmap,
                    ImageBytes = bytes,
                    Palette = Color.FromArgb(model.A, model.R, model.G, model.B)
                };
            }
            catch (Exception e)
            {
                Debug.WriteLine("ReadArtworkAsync failed for " + imageFile + ": " + e);
                return null;
            }
        }

        private async Task SaveTextAsync(string[] folderPath, string fileName, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            try
            {
                StorageFolder folder = await OpenFolderAsync(true, folderPath);

                await LockedAsync(folder, () => WithRetryAsync(async () =>
                {
                    StorageFile file = await folder.CreateFileAsync(fileName, CreationCollisionOption.ReplaceExisting);

                    await FileIO.WriteTextAsync(file, text);

                    return true;
                }));
            }
            catch (Exception e)
            {
                Debug.WriteLine("SaveTextAsync failed for " + fileName + ": " + e);
            }
        }

        // Returns (null, false) when nothing is cached. IsStale is true when the file is older than
        // maxAge (use null for "never stale"). legacyFileName is renamed to fileName if found.
        private async Task<(string Text, bool IsStale)> LoadTextAsync(
            string[] folderPath, string fileName, string legacyFileName, TimeSpan? maxAge)
        {
            try
            {
                StorageFolder folder = await OpenFolderAsync(false, folderPath);

                if (folder == null)
                    return (null, false);

                return await LockedAsync(folder, () => WithRetryAsync(async () =>
                {
                    IStorageItem item = await folder.TryGetItemAsync(fileName);

                    if (item == null && legacyFileName != null)
                    {
                        if ((await folder.TryGetItemAsync(legacyFileName)) is StorageFile legacy)
                        {
                            await legacy.RenameAsync(fileName, NameCollisionOption.ReplaceExisting);
                            item = legacy;
                        }
                    }

                    if (!(item is StorageFile file))
                        return ((string)null, false);

                    string text = await FileIO.ReadTextAsync(file);

                    if (string.IsNullOrWhiteSpace(text))
                        return ((string)null, false);

                    bool isStale = false;

                    if (maxAge.HasValue)
                    {
                        var properties = await file.GetBasicPropertiesAsync();
                        isStale = DateTimeOffset.UtcNow - properties.DateModified > maxAge.Value;
                    }

                    return (text, isStale);
                }));
            }
            catch (Exception e)
            {
                Debug.WriteLine("LoadTextAsync failed for " + fileName + ": " + e);
                return (null, false);
            }
        }

        private async Task DeleteFileAsync(string[] folderPath, params string[] fileNames)
        {
            try
            {
                StorageFolder folder = await OpenFolderAsync(false, folderPath);

                if (folder == null)
                    return;

                await LockedAsync(folder, () => WithRetryAsync(async () =>
                {
                    foreach (string name in fileNames)
                    {
                        IStorageItem item = await folder.TryGetItemAsync(name);

                        if (item != null)
                            await item.DeleteAsync(StorageDeleteOption.PermanentDelete);
                    }

                    return true;
                }));
            }
            catch (Exception e)
            {
                Debug.WriteLine("DeleteFileAsync failed: " + e);
            }
        }

        private async Task DeleteFolderAsync(string[] folderPath)
        {
            try
            {
                StorageFolder folder = await OpenFolderAsync(false, folderPath);

                if (folder != null)
                    await folder.DeleteAsync(StorageDeleteOption.PermanentDelete);
            }
            catch (Exception e)
            {
                Debug.WriteLine("DeleteFolderAsync failed: " + e);
            }
        }

        private void RemoveFromMemory(string exactKey, string prefix = null)
        {
            memoryCache.TryRemove(exactKey, out _);

            if (prefix == null)
                return;

            foreach (string key in memoryCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                memoryCache.TryRemove(key, out _);
        }

        // ---- thumb (shared by artists, albums, playlists) ----

        private async Task SaveThumbAsync(string memoryKey, string[] thumbFolderPath, MediaArtwork artwork)
        {
            if (artwork == null || artwork.ImageBytes == null)
                return;

            memoryCache[memoryKey] = artwork;

            await WriteArtworkAsync(
                await OpenFolderAsync(true, thumbFolderPath), ThumbImageFile, ThumbPaletteFile, artwork);
        }

        private async Task<MediaArtwork> LoadThumbAsync(
            string memoryKey, string[] thumbFolderPath, string[] legacyOwnerPath)
        {
            if (memoryCache.TryGetValue(memoryKey, out MediaArtwork cached))
                return cached;

            StorageFolder thumbFolder = await OpenFolderAsync(false, thumbFolderPath);

            MediaArtwork artwork = await ReadArtworkAsync(thumbFolder, ThumbImageFile, ThumbPaletteFile);

            if (artwork == null && legacyOwnerPath != null &&
                await MigrateLegacyThumbAsync(legacyOwnerPath, thumbFolderPath))
            {
                artwork = await ReadArtworkAsync(
                    await OpenFolderAsync(false, thumbFolderPath), ThumbImageFile, ThumbPaletteFile);
            }

            if (artwork != null)
                memoryCache[memoryKey] = artwork;

            return artwork;
        }

        // Old layout: {owner}/cover.jpg + {owner}/palette.json  ->  new thumb folder.
        private async Task<bool> MigrateLegacyThumbAsync(string[] ownerPath, string[] thumbFolderPath)
        {
            try
            {
                StorageFolder owner = await OpenFolderAsync(false, ownerPath);

                if (owner == null)
                    return false;

                var cover = (await owner.TryGetItemAsync(LegacyCoverFile)) as StorageFile;
                var palette = (await owner.TryGetItemAsync(LegacyPaletteFile)) as StorageFile;

                if (cover == null || palette == null)
                    return false;

                StorageFolder thumbFolder = await OpenFolderAsync(true, thumbFolderPath);

                await cover.MoveAsync(thumbFolder, ThumbImageFile, NameCollisionOption.ReplaceExisting);
                await palette.MoveAsync(thumbFolder, ThumbPaletteFile, NameCollisionOption.ReplaceExisting);

                return true;
            }
            catch (Exception e)
            {
                Debug.WriteLine("MigrateLegacyThumbAsync failed: " + e);
                return false;
            }
        }

        // =====================================================================
        // ARTISTS
        //   artists/{id}/images/thumb/thumb.jpeg + thumb_palette.json
        //   artists/{id}/images/{n}.jpeg + {n}.json        (n = 1, 2, 3 ...)
        //   artists/{id}/response.json
        // =====================================================================

        public Task SaveArtistArtworkAsync(string artistId, MediaArtwork artwork)
            => SaveThumbAsync(ArtistKey(artistId), ArtistPath(artistId, ImagesName, ThumbName), artwork);

        public Task<MediaArtwork> LoadArtistArtworkAsync(string artistId)
            => LoadThumbAsync(ArtistKey(artistId), ArtistPath(artistId, ImagesName, ThumbName), ArtistPath(artistId));

        // ---- fan art / slideshow images (numbered from 1) ----

        public void CacheArtistSlideshowArtworks(string artistId, List<MediaArtwork> artworks)
        {
            slideshowMemoryCache[artistId] = artworks;
        }

        public async Task SaveArtistSlideshowArtworkAsync(string artistId, int number, MediaArtwork artwork)
        {
            if (artwork == null || artwork.ImageBytes == null)
                return;

            memoryCache[ArtistImagePrefix(artistId) + number] = artwork;

            await WriteArtworkAsync(
                await OpenFolderAsync(true, ArtistPath(artistId, ImagesName)),
                number + ImageExt,
                number + ".json",
                artwork);
        }

        public async Task<MediaArtwork> LoadArtistSlideshowArtworkAsync(string artistId, int number)
        {
            string key = ArtistImagePrefix(artistId) + number;

            if (memoryCache.TryGetValue(key, out MediaArtwork cached))
                return cached;

            MediaArtwork artwork = await ReadArtworkAsync(
                await OpenFolderAsync(false, ArtistPath(artistId, ImagesName)),
                number + ImageExt,
                number + ".json");

            if (artwork != null)
                memoryCache[key] = artwork;

            return artwork;
        }

        // Every numbered image of the artist, in order.
        public async Task<List<MediaArtwork>> LoadArtistSlideshowArtworksAsync(string artistId)
        {
            if (slideshowMemoryCache.TryGetValue(artistId, out var cached))
                return cached;

            var results = new List<MediaArtwork>();

            try
            {
                StorageFolder folder = await OpenFolderAsync(false, ArtistPath(artistId, ImagesName));

                if (folder == null)
                    return results;

                var numbers = new List<int>();

                foreach (StorageFile file in await folder.GetFilesAsync())
                {
                    if (!file.Name.EndsWith(ImageExt, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string stem = file.Name.Substring(0, file.Name.Length - ImageExt.Length);

                    if (int.TryParse(stem, out int number))
                        numbers.Add(number);
                }

                numbers.Sort();

                foreach (int number in numbers)
                {
                    MediaArtwork artwork = await LoadArtistSlideshowArtworkAsync(artistId, number);

                    if (artwork != null)
                        results.Add(artwork);
                }
            }
            catch (Exception e)
            {
                Debug.WriteLine("LoadArtistSlideshowArtworksAsync failed: " + e);
            }

            if (results.Count > 0)
                slideshowMemoryCache[artistId] = results;

            return results;
        }

        // Deletes only the numbered fan art images (keeps the thumb and response.json).
        public async Task ClearArtistSlideshowAsync(string artistId)
        {
            slideshowMemoryCache.TryRemove(artistId, out _);

            foreach (string key in memoryCache.Keys
                         .Where(k => k.StartsWith(ArtistImagePrefix(artistId), StringComparison.Ordinal)).ToList())
                memoryCache.TryRemove(key, out _);

            try
            {
                StorageFolder folder = await OpenFolderAsync(false, ArtistPath(artistId, ImagesName));

                if (folder == null)
                    return;

                foreach (StorageFile file in await folder.GetFilesAsync())
                    await file.DeleteAsync(StorageDeleteOption.PermanentDelete);
            }
            catch (Exception e)
            {
                Debug.WriteLine("ClearArtistSlideshowAsync failed: " + e);
            }
        }

        // ---- response.json ----

        public Task SaveArtistProfileJsonAsync(string artistId, string json)
            => SaveTextAsync(ArtistPath(artistId), ResponseFile, json);

        public async Task<(string Json, bool IsStale)> LoadArtistProfileJsonAsync(string artistId, TimeSpan maxAge)
        {
            var (text, isStale) = await LoadTextAsync(ArtistPath(artistId), ResponseFile, LegacyProfileFile, maxAge);
            return (text, isStale);
        }

        // Forces the next lookup to hit TheAudioDB again.
        public Task ClearArtistProfileAsync(string artistId)
            => DeleteFileAsync(ArtistPath(artistId), ResponseFile, LegacyProfileFile);

        // Removes the whole artist folder (thumb, fan art, response.json).
        public async Task ClearArtistAsync(string artistId)
        {
            RemoveFromMemory(ArtistKey(artistId), ArtistImagePrefix(artistId));
            slideshowMemoryCache.TryRemove(artistId, out _);

            await DeleteFolderAsync(ArtistPath(artistId));
        }

        // =====================================================================
        // ALBUMS
        //   albums/{id}/thumb/thumb.jpeg + thumb_palette.json
        //   albums/{id}/response.json
        // =====================================================================

        public Task SaveAlbumArtworkAsync(string albumId, MediaArtwork artwork)
            => SaveThumbAsync(AlbumKey(albumId), AlbumPath(albumId, ThumbName), artwork);

        public Task<MediaArtwork> LoadAlbumArtworkAsync(string albumId)
            => LoadThumbAsync(AlbumKey(albumId), AlbumPath(albumId, ThumbName), AlbumPath(albumId));

        public Task SaveAlbumProfileJsonAsync(string albumId, string json)
            => SaveTextAsync(AlbumPath(albumId), ResponseFile, json);

        public async Task<(string Json, bool IsStale)> LoadAlbumProfileJsonAsync(string albumId, TimeSpan maxAge)
        {
            var (text, isStale) = await LoadTextAsync(AlbumPath(albumId), ResponseFile, LegacyProfileFile, maxAge);
            return (text, isStale);
        }

        public Task ClearAlbumProfileAsync(string albumId)
            => DeleteFileAsync(AlbumPath(albumId), ResponseFile, LegacyProfileFile);

        public async Task ClearAlbumAsync(string albumId)
        {
            RemoveFromMemory(AlbumKey(albumId));

            await DeleteFolderAsync(AlbumPath(albumId));
        }

        // =====================================================================
        // PLAYLISTS
        //   playlists/{id}/thumb/thumb.jpeg + thumb_palette.json   (user selected photo)
        //   playlists/{id}/bio.txt                                  (user written description)
        // =====================================================================

        public Task SavePlaylistThumbAsync(string playlistId, MediaArtwork artwork)
            => SaveThumbAsync(PlaylistKey(playlistId), PlaylistPath(playlistId, ThumbName), artwork);

        public Task<MediaArtwork> LoadPlaylistThumbAsync(string playlistId)
            => LoadThumbAsync(PlaylistKey(playlistId), PlaylistPath(playlistId, ThumbName), null);

        /// <summary>
        /// Takes the photo the user picked (e.g. from a FileOpenPicker), builds its palette, saves it as
        /// the playlist thumb and returns it ready to display.
        /// </summary>
        public async Task<MediaArtwork> SavePlaylistThumbFromFileAsync(string playlistId, StorageFile file)
        {
            if (file == null)
                return null;

            try
            {
                IBuffer buffer = await FileIO.ReadBufferAsync(file);

                byte[] bytes = new byte[buffer.Length];
                DataReader.FromBuffer(buffer).ReadBytes(bytes);

                var stream = new InMemoryRandomAccessStream();
                await stream.WriteAsync(buffer);
                stream.Seek(0);

                BitmapImage bitmap = await BitmapFromStreamAsync(stream);

                var artwork = new MediaArtwork
                {
                    Image = bitmap,
                    ImageBytes = bytes,
                    Palette = await ColorUtils.GeneratePaletteAsync(bytes)
                };

                await SavePlaylistThumbAsync(playlistId, artwork);

                return artwork;
            }
            catch (Exception e)
            {
                Debug.WriteLine("SavePlaylistThumbFromFileAsync failed: " + e);
                return null;
            }
        }

        // Removes the user's photo (the playlist falls back to its default look).
        public async Task ClearPlaylistThumbAsync(string playlistId)
        {
            RemoveFromMemory(PlaylistKey(playlistId));

            await DeleteFileAsync(PlaylistPath(playlistId, ThumbName), ThumbImageFile, ThumbPaletteFile);
        }

        // Empty / whitespace text deletes bio.txt.
        public async Task SavePlaylistBioAsync(string playlistId, string bio)
        {
            if (string.IsNullOrWhiteSpace(bio))
            {
                await DeleteFileAsync(PlaylistPath(playlistId), BioFile);
                return;
            }

            await SaveTextAsync(PlaylistPath(playlistId), BioFile, bio);
        }

        public async Task<string> LoadPlaylistBioAsync(string playlistId)
        {
            var (text, _) = await LoadTextAsync(PlaylistPath(playlistId), BioFile, null, null);
            return text;
        }

        // Call when a playlist is deleted: removes its thumb and bio.
        public async Task ClearPlaylistAsync(string playlistId)
        {
            RemoveFromMemory(PlaylistKey(playlistId));

            await DeleteFolderAsync(PlaylistPath(playlistId));
        }

        // =====================================================================
        // VIDEOS (unchanged layout: Videos/{id}/thumbnail.jpg + palette.json)
        // =====================================================================

        public async Task SaveVideoArtworkAsync(string videoId, MediaArtwork artwork)
        {
            if (artwork == null || artwork.ImageBytes == null)
                return;

            memoryCache[VideoKey(videoId)] = artwork;

            await WriteArtworkAsync(
                await OpenFolderAsync(true, VideoPath(videoId)), "thumbnail.jpg", "palette.json", artwork);
        }

        public async Task<MediaArtwork> LoadVideoArtworkAsync(string videoId)
        {
            if (memoryCache.TryGetValue(VideoKey(videoId), out MediaArtwork cached))
                return cached;

            MediaArtwork artwork = await ReadArtworkAsync(
                await OpenFolderAsync(false, VideoPath(videoId)), "thumbnail.jpg", "palette.json");

            if (artwork != null)
                memoryCache[VideoKey(videoId)] = artwork;

            return artwork;
        }

        // =====================================================================
        // CLEAR EVERYTHING
        // =====================================================================

        public async Task ClearAllAsync()
        {
            try
            {
                StorageFolder mediaCache = await RootFolder.CreateFolderAsync(
                    RootName, CreationCollisionOption.OpenIfExists);

                foreach (var item in await mediaCache.GetItemsAsync())
                    await item.DeleteAsync(StorageDeleteOption.PermanentDelete);

                memoryCache.Clear();
                slideshowMemoryCache.Clear();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("ClearAllAsync failed: " + ex);
            }
        }
    }
}