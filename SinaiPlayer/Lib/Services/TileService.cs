
using SinaiPlayer.Lib.Enums;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services.Requests;
using SinaiPlayer.Lib.Utils;
using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Xml.Dom;
using Windows.Storage;
using Windows.UI.Notifications;

namespace SinaiPlayer.Lib.Services
{
    public static class TileService
    {
        // Prevent older artwork requests from updating newer tracks.
        private static int _updateVersion;

        public static async Task ShowLiveTile(MediaFile file)
        {
            if (file == null)
                return;

            int updateVersion = Interlocked.Increment(ref _updateVersion);

            try
            {
                // Load artwork using the existing media artwork pipeline.
                Uri artworkUri = await PrepareTileArtworkAsync(file);

                // Check whether another track was requested.
                if (updateVersion != Volatile.Read(ref _updateVersion))
                    return;

                // Generate native Windows 10 tile XML.
                XmlDocument tileXml = CreateTileXml(file, artworkUri);

                // Check again before updating the tile.
                if (updateVersion != Volatile.Read(ref _updateVersion))
                    return;

                TileNotification notification =
                    new TileNotification(tileXml);

                TileUpdateManager
                    .CreateTileUpdaterForApplication()
                    .Update(notification);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "TileService.ShowLiveTile failed: " + ex);
            }
        }

        public static void StopLiveTile()
        {
            Interlocked.Increment(ref _updateVersion);

            try
            {
                TileUpdateManager
                    .CreateTileUpdaterForApplication()
                    .Clear();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "TileService.StopLiveTile failed: " + ex);
            }
        }

        // ---------------------------------------------------------
        // Native Windows 10 Tile XML generation
        // ---------------------------------------------------------

        private static XmlDocument CreateTileXml(
            MediaFile file,
            Uri artworkUri)
        {
            XmlDocument xml = new XmlDocument();

            XmlElement tile = xml.CreateElement("tile");
            XmlElement visual = xml.CreateElement("visual");

            // Medium tile.
            visual.AppendChild(
                CreateTileBinding(xml, "TileMedium", file, artworkUri));

            // Wide tile.
            visual.AppendChild(
                CreateTileBinding(xml, "TileWide", file, artworkUri));

            // Large tile.
            visual.AppendChild(
                CreateTileBinding(xml, "TileLarge", file, artworkUri));

            tile.AppendChild(visual);

            xml.AppendChild(tile);

            return xml;
        }

        private static XmlElement CreateTileBinding(
            XmlDocument xml,
            string template,
            MediaFile file,
            Uri artworkUri)
        {
            XmlElement binding = xml.CreateElement("binding");

            binding.SetAttribute("template", template);

            // Media title.
            string title = !string.IsNullOrWhiteSpace(file.Title)
                ? file.Title
                : file.FileName;

            AddText(xml, binding, title);

            // Audio information.
            if (file.Type == MediaType.Audio)
            {
                string artistAlbum =
                    (file.Artist ?? string.Empty) +
                    " \u2022 " +
                    (file.Album ?? string.Empty);

                AddText(xml, binding, artistAlbum);
                AddText(xml, binding, "Song");
            }
            // Video information.
            else if (file.Type == MediaType.Video)
            {
                AddText(xml, binding, "Video");
            }

            // Artwork.
            if (artworkUri != null)
            {
                XmlElement image = xml.CreateElement("image");

                image.SetAttribute("placement", "peek");
                image.SetAttribute("src", artworkUri.ToString());
                image.SetAttribute("alt", title);

                binding.AppendChild(image);
            }

            return binding;
        }

        private static void AddText(
            XmlDocument xml,
            XmlElement binding,
            string text)
        {
            XmlElement adaptiveText = xml.CreateElement("text");

            adaptiveText.InnerText = text ?? string.Empty;

            binding.AppendChild(adaptiveText);
        }

        // ---------------------------------------------------------
        // Artwork preparation
        // ---------------------------------------------------------

        /// <summary>
        /// Loads artwork using the same cache and thumbnail pipeline
        /// used by the media player and SMTC.
        /// </summary>
        private static async Task<Uri> PrepareTileArtworkAsync(
            MediaFile file)
        {
            if (file == null)
                return null;

            MediaArtwork artwork = null;
            string cacheKey = null;

            if (file.Type == MediaType.Audio)
            {
                cacheKey = !string.IsNullOrWhiteSpace(file.AlbumId)
                    ? file.AlbumId
                    : file.Id;

                if (!string.IsNullOrWhiteSpace(cacheKey))
                {
                    // Try cached album artwork first.
                    artwork = await MediaCacheManager.Instance
                        .LoadAlbumArtworkAsync(cacheKey);

                    // Generate artwork if it is not cached.
                    if (artwork == null)
                    {
                        var request = new SongThumbnailRequest(
                            cacheKey,
                            file.Path);

                        artwork = await request.LoadAsync();
                    }
                }
            }
            else if (file.Type == MediaType.Video)
            {
                cacheKey = file.Id;

                if (!string.IsNullOrWhiteSpace(cacheKey))
                {
                    // Try cached video thumbnail first.
                    artwork = await MediaCacheManager.Instance
                        .LoadVideoArtworkAsync(cacheKey);

                    // Generate thumbnail if it is not cached.
                    if (artwork == null)
                    {
                        var request = new VideoThumbnailRequest(
                            cacheKey,
                            file.Path);

                        artwork = await request.LoadAsync();
                    }
                }
                else
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            if (artwork?.ImageBytes == null ||
                artwork.ImageBytes.Length == 0)
            {
                return null;
            }

            return await SaveTileArtworkAsync(
                file,
                cacheKey,
                artwork.ImageBytes);
        }

        // ---------------------------------------------------------
        // Save artwork in LocalFolder
        // ---------------------------------------------------------

        /// <summary>
        /// Saves artwork in LocalFolder because Windows tile
        /// notifications support ms-appdata:///local/ URIs.
        /// </summary>
        private static async Task<Uri> SaveTileArtworkAsync(
            MediaFile file,
            string cacheKey,
            byte[] imageBytes)
        {
            if (imageBytes == null || imageBytes.Length == 0)
                return null;

            if (string.IsNullOrWhiteSpace(cacheKey))
                cacheKey = file?.Path;

            if (string.IsNullOrWhiteSpace(cacheKey))
                return null;

            StorageFolder root = ApplicationData.Current.LocalFolder;

            StorageFolder tileFolder =
                await root.CreateFolderAsync(
                    "TileArtwork",
                    CreationCollisionOption.OpenIfExists);

            // Generate a safe filename.
            string safeName = Uri.EscapeDataString(cacheKey);

            // Artwork is stored as JPEG by the existing cache pipeline.
            string fileName = safeName + ".jpg";

            StorageFile imageFile =
                await tileFolder.CreateFileAsync(
                    fileName,
                    CreationCollisionOption.ReplaceExisting);

            await FileIO.WriteBytesAsync(imageFile, imageBytes);

            return new Uri(
                "ms-appdata:///local/TileArtwork/" +
                safeName +
                ".jpg");
        }
    }
}
