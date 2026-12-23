using SinaiPlayer.Lib.Models;

namespace SinaiPlayer.Lib.UI.ViewModels
{
    public sealed partial class FolderViewModel : BaseViewModel
    {
        public FolderEntry Item { get; }

        public FolderViewModel(FolderEntry folder)
        {
            Item = folder;
        }

        // MediaFolder.Id - only meaningful for folders the user added.
        public string Id => Item.RootId;

        public string Path => Item.Path;

        public bool IsRoot => Item.IsRoot;

        public string Title => string.IsNullOrWhiteSpace(Item.Name) ? Item.Path : Item.Name;

        // "12 songs • 3 videos"
        public string SubTitle => Item.Subtitle;

        public string DateText => Item.IsRoot
            ? "Added " + Item.Date.ToString("d")
            : Item.Date.ToString("d");
    }
}