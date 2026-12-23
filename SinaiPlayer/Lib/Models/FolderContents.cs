using System.Collections.Generic;

namespace SinaiPlayer.Lib.Models
{
    /// <summary>The result of opening a folder: sub-folders and files, kept separate.</summary>
    public sealed class FolderContents
    {
        public List<FolderEntry> Folders { get; } = new List<FolderEntry>();

        public List<FileEntry> Files { get; } = new List<FileEntry>();

        public bool IsEmpty => Folders.Count == 0 && Files.Count == 0;
    }
}