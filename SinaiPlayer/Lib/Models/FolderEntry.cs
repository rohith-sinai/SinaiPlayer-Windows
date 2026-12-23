using System;

namespace SinaiPlayer.Lib.Models
{
    /// <summary>
    /// A folder row: either a folder the user added (a MediaFolder)
    /// or a sub-folder inside one.
    /// </summary>
    public sealed class FolderEntry
    {
        public string Name { get; set; }

        public string Path { get; set; }

        /// <summary>True for a folder the user added via the picker.</summary>
        public bool IsRoot { get; set; }

        /// <summary>MediaFolder.Id - only set when IsRoot is true.</summary>
        public string RootId { get; set; }

        public int SongCount { get; set; }

        public int VideoCount { get; set; }

        public int ItemCount => SongCount + VideoCount;

        /// <summary>
        /// Roots: when the folder was added.
        /// Sub-folders: DateModified of the newest file inside.
        /// </summary>
        public DateTimeOffset Date { get; set; }

        public string Subtitle
        {
            get
            {
                if (SongCount > 0 && VideoCount > 0)
                    return $"{SongCount} songs • {VideoCount} videos";

                if (VideoCount > 0)
                    return VideoCount == 1 ? "1 video" : $"{VideoCount} videos";

                return SongCount == 1 ? "1 song" : $"{SongCount} songs";
            }
        }
    }
}