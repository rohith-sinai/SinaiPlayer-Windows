using SinaiPlayer.Lib.Enums;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SinaiPlayer.Lib.Loaders
{
    /// <summary>
    /// Builds the data for the Folders page from the already-cached library
    /// (LibraryRepository.MediaFiles) - no disk access, so it is instant.
    ///
    ///   Root level   : FoldersLoader.LoadRootFolders()               -> List&lt;FolderEntry&gt;
    ///   Open a folder: FoldersLoader.LoadFolderContents(path)        -> FolderContents (Folders + Files)
    ///   Go back      : FoldersLoader.GetParentPath(path)             -> null = back to root list
    ///
    /// Folders and files are sorted with the "Folders" sort preference unless
    /// an explicit SortOption is passed.
    /// </summary>
    public sealed class FoldersLoader
    {
        private static readonly char[] Separators = { '\\', '/' };

        // ---------------------------------------------------------------
        // Root level: the folders the user added
        // ---------------------------------------------------------------
        public static List<FolderEntry> LoadRootFolders(SortOption? sort = null)
        {
            var option = sort ?? PreferenceUtils.GetFoldersSortsOrder();

            var files = LibraryRepository.MediaFiles.Where(f => f?.Path != null).ToList();
            var roots = new List<FolderEntry>();

            foreach (var folder in FolderManager.GetFolders())
            {
                if (folder == null || string.IsNullOrWhiteSpace(folder.Path))
                    continue;

                string prefix = TrimEndSeparators(folder.Path) + "\\";

                int songs = 0, videos = 0;

                foreach (var f in files)
                {
                    if (!f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (f.Type == MediaType.Video) videos++;
                    else if (f.Type == MediaType.Audio) songs++;
                }

                roots.Add(new FolderEntry
                {
                    Name = string.IsNullOrWhiteSpace(folder.Title)
                        ? System.IO.Path.GetFileName(TrimEndSeparators(folder.Path))
                        : folder.Title,
                    Path = folder.Path,
                    IsRoot = true,
                    RootId = folder.Id,
                    SongCount = songs,
                    VideoCount = videos,
                    Date = folder.DateAdded
                });
            }

            return SortFolders(roots, option).ToList();
        }

        // ---------------------------------------------------------------
        // Inside a folder: sub-folders and media files
        // ---------------------------------------------------------------
        public static FolderContents LoadFolderContents(string folderPath, SortOption? sort = null)
        {
            var result = new FolderContents();

            if (string.IsNullOrWhiteSpace(folderPath))
                return result;

            var option = sort ?? PreferenceUtils.GetFoldersSortsOrder();

            string prefix = TrimEndSeparators(folderPath) + "\\";

            var subFolders = new Dictionary<string, FolderEntry>(StringComparer.OrdinalIgnoreCase);
            var fileEntries = new List<FileEntry>();

            foreach (var f in LibraryRepository.MediaFiles.ToList())
            {
                if (f?.Path == null || !f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string relative = f.Path.Substring(prefix.Length);
                int sep = relative.IndexOfAny(Separators);

                // No more separators => the file sits directly in this folder.
                if (sep < 0)
                {
                    fileEntries.Add(new FileEntry(f));
                    continue;
                }

                // Otherwise it lives in a sub-folder; group by the first segment.
                string name = relative.Substring(0, sep);

                if (!subFolders.TryGetValue(name, out var entry))
                {
                    entry = new FolderEntry
                    {
                        Name = name,
                        Path = prefix + name,
                        Date = f.DateModified
                    };
                    subFolders[name] = entry;
                }

                if (f.Type == MediaType.Video) entry.VideoCount++;
                else if (f.Type == MediaType.Audio) entry.SongCount++;

                if (f.DateModified > entry.Date)
                    entry.Date = f.DateModified;
            }

            result.Folders.AddRange(SortFolders(subFolders.Values, option));
            result.Files.AddRange(SortFiles(fileEntries, option));

            return result;
        }

        // ---------------------------------------------------------------
        // Navigation helper
        // ---------------------------------------------------------------

        /// <summary>
        /// Returns the parent folder's path, or null when the given path is one
        /// of the added root folders (i.e. go back to the root list).
        /// </summary>
        public static string GetParentPath(string currentPath)
        {
            if (string.IsNullOrWhiteSpace(currentPath))
                return null;

            string current = TrimEndSeparators(currentPath);

            bool isRoot = FolderManager.GetFolders().Any(f =>
                !string.IsNullOrWhiteSpace(f?.Path) &&
                string.Equals(TrimEndSeparators(f.Path), current, StringComparison.OrdinalIgnoreCase));

            if (isRoot)
                return null;

            int idx = current.LastIndexOfAny(Separators);
            return idx > 0 ? current.Substring(0, idx) : null;
        }

        // ---------------------------------------------------------------
        // Sorting
        // ---------------------------------------------------------------

        // Folders only have a name and a date, so every other option falls back to name.
        private static IEnumerable<FolderEntry> SortFolders(IEnumerable<FolderEntry> folders, SortOption option)
        {
            switch (option)
            {
                case SortOption.DateAdded:
                    return folders
                        .OrderByDescending(x => x.Date)
                        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

                default:
                    return folders
                        .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
            }
        }

        private static IEnumerable<FileEntry> SortFiles(IEnumerable<FileEntry> files, SortOption option)
        {
            switch (option)
            {
                case SortOption.DateAdded:
                    // Same stand-in the Songs page uses: DateModified.
                    return files
                        .OrderByDescending(x => x.File.DateModified)
                        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

                case SortOption.Artist:
                    return files
                        .OrderBy(x => string.IsNullOrWhiteSpace(x.File.Artist) ? 1 : 0)   // unknown last
                        .ThenBy(x => x.File.Artist ?? "", StringComparer.OrdinalIgnoreCase)
                        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

                case SortOption.Album:
                    return files
                        .OrderBy(x => string.IsNullOrWhiteSpace(x.File.Album) ? 1 : 0)
                        .ThenBy(x => x.File.Album ?? "", StringComparer.OrdinalIgnoreCase)
                        .ThenBy(x => x.File.TrackNumber)
                        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

                case SortOption.Year:
                    return files
                        .OrderBy(x => x.File.Year == 0 ? 1 : 0)                            // unknown last
                        .ThenByDescending(x => x.File.Year)
                        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

                case SortOption.Title:
                default:
                    return files
                        .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
            }
        }

        private static string TrimEndSeparators(string path)
        {
            return path.TrimEnd(Separators);
        }
    }
}