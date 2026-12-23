using SinaiPlayer.Lib.Enums;
using System;

namespace SinaiPlayer.Lib.Models
{
    /// <summary>
    /// A media file row inside a folder. Wraps the library's MediaFile.
    /// </summary>
    public sealed class FileEntry
    {
        public FileEntry(MediaFile file)
        {
            File = file ?? throw new ArgumentNullException(nameof(file));
        }

        public MediaFile File { get; }

        public string Path => File.Path;

        public DateTimeOffset Date => File.DateModified;

        public bool IsVideo => File.Type == MediaType.Video;

        /// <summary>Audio shows its tag title when present; everything else shows the file name.</summary>
        public string Name =>
            File.Type == MediaType.Audio && !string.IsNullOrWhiteSpace(File.Title)
                ? File.Title
                : File.FileName;

        public string Subtitle
        {
            get
            {
                string ext = File.Extension?.TrimStart('.').ToUpperInvariant() ?? string.Empty;

                if (IsVideo)
                    return ext;

                bool hasArtist = !string.IsNullOrWhiteSpace(File.Artist);
                bool hasAlbum = !string.IsNullOrWhiteSpace(File.Album);

                if (hasArtist && hasAlbum) return $"{File.Artist} • {File.Album}";
                if (hasArtist) return File.Artist;
                if (hasAlbum) return File.Album;
                return ext;
            }
        }
    }
}