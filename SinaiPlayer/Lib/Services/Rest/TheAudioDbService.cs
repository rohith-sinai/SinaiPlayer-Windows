using CommunityToolkit.WinUI.Helpers;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Security.Cryptography;
using Windows.UI.Xaml.Media.Imaging;

namespace SinaiPlayer.Lib.Services.Rest
{
    /// <summary>Which pictures to fetch (and cache) along with the text details.</summary>
    [Flags]
    public enum AudioDbImages
    {
        None = 0,

        /// <summary>Artist thumb / album cover.</summary>
        Thumb = 1,

        /// <summary>Artist fanart 1-4 + wide thumb (the now-playing slideshow).</summary>
        Slideshow = 2,

        /// <summary>Artist: logo, banner, cutout, clearart. Album: back, cd art, spine, 3D images.</summary>
        Extras = 4,

        All = Thumb | Slideshow | Extras
    }

    /// <summary>
    /// The single service for artist AND album information (TheAudioDB, key "123").
    ///
    ///     var artist = await TheAudioDbService.Instance.GetArtistAsync(id, name);
    ///     var album  = await TheAudioDbService.Instance.GetAlbumAsync(id, name, artistName);
    ///     var thumb  = await TheAudioDbService.Instance.GetArtistThumbAsync(id, name);
    ///
    /// Nothing is fetched twice, and every picture that is downloaded is stored on disk:
    ///   * profile  -> memory, then disk (profile.json, refreshed after 30 days), then the API
    ///   * pictures -> memory, then disk (MediaCacheManager folders), then downloaded once and saved
    ///   * simultaneous callers share the same in-flight request
    ///
    /// NOTE: no ConfigureAwait(false) on purpose - BitmapImage must be created on the UI thread,
    /// so call this from the UI thread (view models / pages).
    /// </summary>
    public sealed class TheAudioDbService
    {
        public static TheAudioDbService Instance { get; } = new TheAudioDbService();

        // TheAudioDB public test key (rate limited to roughly 30 requests / minute).
        private const string ApiKey = "123";

        private const string BaseUrl = "https://www.theaudiodb.com/api/v1/json/" + ApiKey + "/";

        private static readonly TimeSpan ProfileMaxAge = TimeSpan.FromDays(30);

        private readonly HttpClient client;

        // The free key is rate limited, so keep API calls low; the image CDN is less strict.
        private readonly SemaphoreSlim apiGate = new SemaphoreSlim(2);
        private readonly SemaphoreSlim imageGate = new SemaphoreSlim(4);

        // In-flight / finished work, keyed by artistId / albumId (the ids MediaCacheManager uses).
        private readonly ConcurrentDictionary<string, Task<AudioDbArtist>> artistProfiles =
            new ConcurrentDictionary<string, Task<AudioDbArtist>>();

        private readonly ConcurrentDictionary<string, Task<AudioDbAlbum>> albumProfiles =
            new ConcurrentDictionary<string, Task<AudioDbAlbum>>();

        // One entry per picture, e.g. "artist:42:logo", "album:7:back".
        private readonly ConcurrentDictionary<string, Task<MediaArtwork>> pictures =
            new ConcurrentDictionary<string, Task<MediaArtwork>>();

        private TheAudioDbService()
        {
            client = new HttpClient(new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.GZip |
                                         System.Net.DecompressionMethods.Deflate
            });

            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "SinaiPlayer/1.0 (https://rohithsinai.com; business.rohithsinai@gmail.com)");
        }

        private static bool IsOnline =>
            NetworkHelper.Instance.ConnectionInformation.IsInternetAvailable;

        // =====================================================================
        // PUBLIC API - ARTIST
        // =====================================================================

        /// <summary>
        /// The artist's full TheAudioDB profile plus whichever pictures were asked for.
        /// Returns null if the artist isn't on TheAudioDB, or nothing is cached and there is no internet.
        /// </summary>
        public async Task<AudioDbArtist> GetArtistAsync(
            string artistId, string artistName, AudioDbImages images = AudioDbImages.All)
        {
            if (string.IsNullOrWhiteSpace(artistId))
                return null;

            if (!ArtistNameHelper.IsValidArtistName(artistName))
                return null;

            string cleanName = ArtistNameHelper.CleanArtistName(artistName)?.Trim();

            if (string.IsNullOrEmpty(cleanName))
                return null;

            AudioDbArtist profile = await GetMemoizedAsync(
                artistProfiles, artistId, () => LoadArtistProfileAsync(artistId, cleanName), "artist " + cleanName);

            if (profile == null)
                return null;

            // Every caller gets its own copy, so images/shuffling never leak between callers.
            AudioDbArtist artist = profile.Copy();

            if (images != AudioDbImages.None)
                await LoadArtistImagesAsync(artistId, artist, images);

            return artist;
        }

        /// <summary>Convenience overload for "fetchImages" style flags.</summary>
        public Task<AudioDbArtist> GetArtistAsync(string artistId, string artistName, bool includeImages)
            => GetArtistAsync(artistId, artistName, includeImages ? AudioDbImages.All : AudioDbImages.None);

        /// <summary>
        /// Just the artist picture (this replaces DeezerService.FetchArtistImageAsync).
        /// Stored as the artist's cover.jpg, so an existing cover is reused without any network call.
        /// </summary>
        public async Task<MediaArtwork> GetArtistThumbAsync(string artistId, string artistName)
        {
            if (string.IsNullOrWhiteSpace(artistId))
                return null;

            var cached = await MediaCacheManager.Instance.LoadArtistArtworkAsync(artistId);

            if (cached != null)
                return cached;

            AudioDbArtist artist = await GetArtistAsync(artistId, artistName, AudioDbImages.Thumb);

            return artist?.Thumb;
        }

        // =====================================================================
        // PUBLIC API - ALBUM
        // =====================================================================

        /// <summary>
        /// The album's full TheAudioDB profile plus whichever pictures were asked for
        /// (Thumb = cover, Extras = back, cd art, spine, 3D images; Slideshow does nothing here).
        /// </summary>
        public async Task<AudioDbAlbum> GetAlbumAsync(
            string albumId, string albumName, string artistName,
            AudioDbImages images = AudioDbImages.Thumb | AudioDbImages.Extras)
        {
            if (string.IsNullOrWhiteSpace(albumId) || string.IsNullOrWhiteSpace(albumName))
                return null;

            if (!ArtistNameHelper.IsValidArtistName(artistName))
                return null;

            string cleanArtist = ArtistNameHelper.CleanArtistName(artistName)?.Trim();
            string cleanAlbum = CleanAlbumName(albumName);

            if (string.IsNullOrEmpty(cleanArtist) || string.IsNullOrEmpty(cleanAlbum))
                return null;

            AudioDbAlbum profile = await GetMemoizedAsync(
                albumProfiles, albumId, () => LoadAlbumProfileAsync(albumId, cleanAlbum, cleanArtist), "album " + cleanAlbum);

            if (profile == null)
                return null;

            AudioDbAlbum album = profile.Copy();

            if (images != AudioDbImages.None)
                await LoadAlbumImagesAsync(albumId, album, images);

            return album;
        }

        /// <summary>
        /// The online album cover. Saved as Albums/{id}/Extras/thumb.jpg - deliberately NOT as cover.jpg,
        /// which belongs to the artwork read from the local files.
        /// </summary>
        public async Task<MediaArtwork> GetAlbumThumbAsync(string albumId, string albumName, string artistName)
        {
            if (string.IsNullOrWhiteSpace(albumId))
                return null;

            var cached = await MediaCacheManager.Instance.LoadAlbumImageAsync(albumId, "thumb");

            if (cached != null)
                return cached;

            AudioDbAlbum album = await GetAlbumAsync(albumId, albumName, artistName, AudioDbImages.Thumb);

            return album?.Thumb;
        }

        /// <summary>Drops the in-memory results only (disk cache is untouched).</summary>
        public void ClearMemoryCache()
        {
            artistProfiles.Clear();
            albumProfiles.Clear();
            pictures.Clear();
        }

        // =====================================================================
        // ARTIST PROFILE
        // =====================================================================

        private Task<AudioDbArtist> LoadArtistProfileAsync(string artistId, string cleanName)
        {
            return LoadProfileAsync(
                () => MediaCacheManager.Instance.LoadArtistProfileJsonAsync(artistId, ProfileMaxAge),
                json => MediaCacheManager.Instance.SaveArtistProfileJsonAsync(artistId, json),
                () => FetchArtistJsonAsync(cleanName),
                ParseArtist);
        }

        // Raw JSON of the best-matching artist, or null if TheAudioDB has none. Throws on network errors.
        private async Task<string> FetchArtistJsonAsync(string cleanName)
        {
            string json = await GetApiStringAsync(BaseUrl + "search.php?s=" + Uri.EscapeDataString(cleanName));

            using (var doc = JsonDocument.Parse(json))
            {
                if (!doc.RootElement.TryGetProperty("artists", out var artists) ||
                    artists.ValueKind != JsonValueKind.Array ||
                    artists.GetArrayLength() == 0)
                {
                    return null; // {"artists":null}
                }

                // Prefer an exact (case-insensitive) name match, otherwise the first result.
                JsonElement chosen = artists[0];

                foreach (var candidate in artists.EnumerateArray())
                {
                    if (candidate.TryGetProperty("strArtist", out var name) &&
                        name.ValueKind == JsonValueKind.String &&
                        string.Equals(name.GetString(), cleanName, StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = candidate;
                        break;
                    }
                }

                return chosen.GetRawText();
            }
        }

        private static AudioDbArtist ParseArtist(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                    return AudioDbArtist.FromJson(doc.RootElement);
            }
            catch (JsonException e)
            {
                Debug.WriteLine("Cached artist profile was corrupt: " + e.Message);
                return null;
            }
        }

        // =====================================================================
        // ALBUM PROFILE
        // =====================================================================

        private Task<AudioDbAlbum> LoadAlbumProfileAsync(string albumId, string cleanAlbum, string cleanArtist)
        {
            return LoadProfileAsync(
                () => MediaCacheManager.Instance.LoadAlbumProfileJsonAsync(albumId, ProfileMaxAge),
                json => MediaCacheManager.Instance.SaveAlbumProfileJsonAsync(albumId, json),
                () => FetchAlbumJsonAsync(cleanAlbum, cleanArtist),
                ParseAlbum);
        }

        private async Task<string> FetchAlbumJsonAsync(string cleanAlbum, string cleanArtist)
        {
            string artist = Uri.EscapeDataString(cleanArtist);

            // 1) Direct search: artist + album.
            string json = await GetApiStringAsync(
                BaseUrl + "searchalbum.php?s=" + artist + "&a=" + Uri.EscapeDataString(cleanAlbum));

            string chosen = PickAlbum(json, cleanAlbum, acceptFirstResult: true);

            if (chosen != null)
                return chosen;

            // 2) Whole discography of the artist, matched by name (handles "Album (Deluxe)" vs "Album" etc).
            json = await GetApiStringAsync(BaseUrl + "searchalbum.php?s=" + artist);

            return PickAlbum(json, cleanAlbum, acceptFirstResult: false);
        }

        private static string PickAlbum(string json, string cleanAlbum, bool acceptFirstResult)
        {
            using (var doc = JsonDocument.Parse(json))
            {
                // Nothing found -> {"album":null}
                if (!doc.RootElement.TryGetProperty("album", out var albums) ||
                    albums.ValueKind != JsonValueKind.Array ||
                    albums.GetArrayLength() == 0)
                {
                    return null;
                }

                string target = Normalize(cleanAlbum);

                JsonElement? exact = null;
                JsonElement? partial = null;

                foreach (var candidate in albums.EnumerateArray())
                {
                    if (!candidate.TryGetProperty("strAlbum", out var nameProp) ||
                        nameProp.ValueKind != JsonValueKind.String)
                        continue;

                    string name = Normalize(nameProp.GetString());

                    if (name == target)
                    {
                        exact = candidate;
                        break;
                    }

                    if (partial == null && name.Length >= 3 && target.Length >= 3 &&
                        (name.Contains(target) || target.Contains(name)))
                    {
                        partial = candidate;
                    }
                }

                JsonElement? chosen = exact ?? partial;

                if (chosen == null && acceptFirstResult)
                    chosen = albums[0];

                return chosen?.GetRawText();
            }
        }

        private static AudioDbAlbum ParseAlbum(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                using (var doc = JsonDocument.Parse(json))
                    return AudioDbAlbum.FromJson(doc.RootElement);
            }
            catch (JsonException e)
            {
                Debug.WriteLine("Cached album profile was corrupt: " + e.Message);
                return null;
            }
        }

        // "Abbey Road (Remastered 2019)" -> "Abbey Road". Only strips bracketed edition tags, so
        // real titles such as "(What's the Story) Morning Glory?" stay untouched.
        private static readonly Regex EditionTag = new Regex(
            @"\s*[\(\[][^\)\]]*(deluxe|edition|remaster|expanded|anniversary|version|bonus|explicit|special|reissue|mono|stereo|disc|cd)[^\)\]]*[\)\]]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string CleanAlbumName(string name)
            => EditionTag.Replace(name ?? string.Empty, string.Empty).Trim();

        private static string Normalize(string value)
            => new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        // =====================================================================
        // SHARED PROFILE LOGIC: disk cache -> API (also refreshes stale copies)
        // =====================================================================

        private async Task<T> LoadProfileAsync<T>(
            Func<Task<(string Json, bool IsStale)>> loadFromDisk,
            Func<string, Task> saveToDisk,
            Func<Task<string>> fetchFromApi,
            Func<string, T> parse) where T : class
        {
            // 1) Disk cache
            var (cachedJson, isStale) = await loadFromDisk();

            T cached = parse(cachedJson);

            if (cached != null && !isStale)
                return cached;

            // 2) API
            if (!IsOnline)
            {
                if (cached != null)
                    return cached; // stale beats nothing when offline

                throw new HttpRequestException("No internet connection.");
            }

            try
            {
                string json = await fetchFromApi();

                if (json == null)
                    return cached; // not on TheAudioDB (keeps an old copy if we had one)

                await saveToDisk(json);

                return parse(json);
            }
            catch (Exception) when (cached != null)
            {
                return cached; // refresh failed, fall back to the stale copy
            }
        }

        // =====================================================================
        // ARTIST PICTURES  (all cached to disk)
        // =====================================================================

        private async Task LoadArtistImagesAsync(string artistId, AudioDbArtist artist, AudioDbImages wanted)
        {
            var cache = MediaCacheManager.Instance;

            // Start everything first so downloads run in parallel (the imageGate limits them).
            Task<MediaArtwork> thumb = null, logo = null, banner = null, cutout = null, clearart = null;
            var slides = new Task<MediaArtwork>[5];

            if (wanted.HasFlag(AudioDbImages.Thumb))
            {
                // cover.jpg - the same file the artist grid reads.
                thumb = GetPictureAsync("artist:" + artistId + ":thumb", artist.ThumbUrl,
                    () => cache.LoadArtistArtworkAsync(artistId),
                    art => cache.SaveArtistArtworkAsync(artistId, art));
            }

            if (wanted.HasFlag(AudioDbImages.Slideshow))
            {
                string[] urls = artist.SlideshowSlotUrls;

                for (int i = 0; i < urls.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(urls[i]))
                        continue;

                    int slot = i; // Images/{slot}.jpg

                    slides[i] = GetPictureAsync("artist:" + artistId + ":slide" + slot, urls[i],
                        () => cache.LoadArtistSlideshowArtworkAsync(artistId, slot),
                        art => cache.SaveArtistSlideshowArtworkAsync(artistId, slot, art));
                }
            }

            if (wanted.HasFlag(AudioDbImages.Extras))
            {
                logo = ArtistExtra(artistId, "logo", artist.LogoUrl);
                banner = ArtistExtra(artistId, "banner", artist.BannerUrl);
                cutout = ArtistExtra(artistId, "cutout", artist.CutoutUrl);
                clearart = ArtistExtra(artistId, "clearart", artist.ClearartUrl);
            }

            artist.Thumb = thumb == null ? null : await thumb;
            artist.Logo = logo == null ? null : await logo;
            artist.Banner = banner == null ? null : await banner;
            artist.Cutout = cutout == null ? null : await cutout;
            artist.Clearart = clearart == null ? null : await clearart;

            var results = new MediaArtwork[5];

            for (int i = 0; i < slides.Length; i++)
                results[i] = slides[i] == null ? null : await slides[i];

            artist.Fanarts = results.Take(4).Where(a => a != null).ToList();
            artist.WideThumb = results[4];
            artist.Artworks = results.Where(a => a != null).ToList();

            // Keep MediaCacheManager's slideshow memory cache in sync, but only when nothing is missing.
            int expected = artist.SlideshowImageUrls.Count();

            if (wanted.HasFlag(AudioDbImages.Slideshow) && expected > 0 && artist.Artworks.Count == expected)
                cache.CacheArtistSlideshowArtworks(artistId, new List<MediaArtwork>(artist.Artworks));
        }

        private Task<MediaArtwork> ArtistExtra(string artistId, string name, string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var cache = MediaCacheManager.Instance;

            return GetPictureAsync("artist:" + artistId + ":" + name, url,
                () => cache.LoadArtistImageAsync(artistId, name),
                art => cache.SaveArtistImageAsync(artistId, name, art));
        }

        // =====================================================================
        // ALBUM PICTURES  (all cached to disk)
        // =====================================================================

        private async Task LoadAlbumImagesAsync(string albumId, AudioDbAlbum album, AudioDbImages wanted)
        {
            Task<MediaArtwork> thumb = null, back = null, cdArt = null, spine = null,
                               case3D = null, flat3D = null, face3D = null, thumb3D = null;

            if (wanted.HasFlag(AudioDbImages.Thumb))
                thumb = AlbumPicture(albumId, "thumb", album.ThumbUrl);

            if (wanted.HasFlag(AudioDbImages.Extras))
            {
                back = AlbumPicture(albumId, "back", album.BackUrl);
                cdArt = AlbumPicture(albumId, "cdart", album.CdArtUrl);
                spine = AlbumPicture(albumId, "spine", album.SpineUrl);
                case3D = AlbumPicture(albumId, "case3d", album.Case3DUrl);
                flat3D = AlbumPicture(albumId, "flat3d", album.Flat3DUrl);
                face3D = AlbumPicture(albumId, "face3d", album.Face3DUrl);
                thumb3D = AlbumPicture(albumId, "thumb3d", album.Thumb3DUrl);
            }

            album.Thumb = thumb == null ? null : await thumb;
            album.Back = back == null ? null : await back;
            album.CdArt = cdArt == null ? null : await cdArt;
            album.Spine = spine == null ? null : await spine;
            album.Case3D = case3D == null ? null : await case3D;
            album.Flat3D = flat3D == null ? null : await flat3D;
            album.Face3D = face3D == null ? null : await face3D;
            album.Thumb3D = thumb3D == null ? null : await thumb3D;
        }

        private Task<MediaArtwork> AlbumPicture(string albumId, string name, string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var cache = MediaCacheManager.Instance;

            return GetPictureAsync("album:" + albumId + ":" + name, url,
                () => cache.LoadAlbumImageAsync(albumId, name),
                art => cache.SaveAlbumImageAsync(albumId, name, art));
        }

        // =====================================================================
        // PICTURE PLUMBING
        // =====================================================================

        // One picture: memory/disk first, download only if missing, save as soon as it arrives.
        private async Task<MediaArtwork> GetPictureAsync(
            string key, string url, Func<Task<MediaArtwork>> loadCached, Func<MediaArtwork, Task> save)
        {
            var task = pictures.GetOrAdd(key, _ => LoadOrDownloadPictureAsync(url, loadCached, save));

            MediaArtwork result;

            try
            {
                result = await task;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("TheAudioDB picture failed (" + key + "): " + ex.Message);
                Evict(pictures, key, task); // transient failure: retry next time
                return null;
            }

            // Offline on first run: don't remember the miss.
            if (result == null && !string.IsNullOrWhiteSpace(url) && !IsOnline)
                Evict(pictures, key, task);

            return result;
        }

        private async Task<MediaArtwork> LoadOrDownloadPictureAsync(
            string url, Func<Task<MediaArtwork>> loadCached, Func<MediaArtwork, Task> save)
        {
            // 1) Disk (memory is handled inside MediaCacheManager) - no network at all.
            MediaArtwork cached = await loadCached();

            if (cached != null)
                return cached;

            if (string.IsNullOrWhiteSpace(url) || !IsOnline)
                return null;

            // 2) Download once...
            MediaArtwork artwork = await DownloadArtworkAsync(url);

            if (artwork == null)
                return null;

            // 3) ...and save it right away. A failed write must not lose the picture we already have.
            try
            {
                await save(artwork);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Saving picture to cache failed: " + ex.Message);
            }

            return artwork;
        }

        // Returns null for "this picture doesn't exist" (404 etc). Throws for transient problems
        // (network down, timeout, 429, 5xx, undecodable bytes) so the caller can retry later.
        private async Task<MediaArtwork> DownloadArtworkAsync(string imageUrl)
        {
            byte[] bytes;

            await imageGate.WaitAsync();
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, NormalizeUrl(imageUrl)))
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                using (var response = await client.SendAsync(request, cts.Token))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        Debug.WriteLine("TheAudioDB image " + (int)response.StatusCode + " " + imageUrl);

                        if ((int)response.StatusCode == 429 || (int)response.StatusCode >= 500)
                            response.EnsureSuccessStatusCode();

                        return null;
                    }

                    bytes = await response.Content.ReadAsByteArrayAsync();
                }
            }
            finally
            {
                imageGate.Release();
            }

            if (bytes == null || bytes.Length == 0)
                return null;

            var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await stream.WriteAsync(CryptographicBuffer.CreateFromByteArray(bytes));
            stream.Seek(0);

            BitmapImage bitmap = await MediaCacheManager.Instance.BitmapFromStreamAsync(stream);

            var palette = await ColorUtils.GeneratePaletteAsync(bytes);

            return new MediaArtwork
            {
                Image = bitmap,
                ImageBytes = bytes,
                Palette = palette
            };
        }

        // Old TheAudioDB links are plain http.
        private static string NormalizeUrl(string url)
        {
            url = url.Trim();

            return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? "https://" + url.Substring("http://".Length)
                : url;
        }

        // =====================================================================
        // HTTP / CACHE HELPERS
        // =====================================================================

        private async Task<string> GetApiStringAsync(string url)
        {
            await apiGate.WaitAsync();
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                using (var response = await client.SendAsync(request, cts.Token))
                {
                    Debug.WriteLine("TheAudioDB " + (int)response.StatusCode + " " + url);

                    response.EnsureSuccessStatusCode();

                    string body = await response.Content.ReadAsStringAsync();

                    // The free key sometimes answers with an empty body when rate limited.
                    if (string.IsNullOrWhiteSpace(body))
                        throw new HttpRequestException("Empty response from TheAudioDB.");

                    return body;
                }
            }
            finally
            {
                apiGate.Release();
            }
        }

        // Shares one in-flight task per key. Failures (offline, server error) aren't remembered so the
        // next call retries; a null result ("not found") IS remembered for this session.
        private async Task<T> GetMemoizedAsync<T>(
            ConcurrentDictionary<string, Task<T>> cache, string key, Func<Task<T>> factory, string label)
            where T : class
        {
            var task = cache.GetOrAdd(key, _ => factory());

            try
            {
                return await task;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("TheAudioDB failed for " + label + ": " + ex.Message);
                Evict(cache, key, task);
                return null;
            }
        }

        // Removes only OUR task, never a newer one another caller may have added.
        private static void Evict<T>(ConcurrentDictionary<string, Task<T>> cache, string key, Task<T> task)
        {
            ((ICollection<KeyValuePair<string, Task<T>>>)cache)
                .Remove(new KeyValuePair<string, Task<T>>(key, task));
        }
    }
}