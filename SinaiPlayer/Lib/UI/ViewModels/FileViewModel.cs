using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services.Requests;
using System.Threading.Tasks;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media.Imaging;

namespace SinaiPlayer.Lib.UI.ViewModels
{
    /// <summary>A media file shown inside the Folders page (audio or video).</summary>
    public sealed partial class FileViewModel : BaseViewModel
    {
        public FileEntry Item { get; }

        public MediaFile File => Item.File;

        public FileViewModel(FileEntry file)
        {
            Item = file;
        }

        private BitmapImage image;

        public BitmapImage Image
        {
            get => image;

            private set
            {
                image = value;
                Notify();
                Notify(nameof(GlyphVisibility));
            }
        }

        private bool isArtworkLoaded;

        // Same lazy pattern as SongViewModel. Only audio has album art here;
        // videos keep their glyph.
        public async Task LoadArtworkAsync()
        {
            if (isArtworkLoaded)
                return;

            isArtworkLoaded = true;

            if (Item.IsVideo)
                return;

            var request = new SongThumbnailRequest(File.AlbumId, File.Path);

            var mediaArtwork = await request.LoadAsync();

            if (mediaArtwork == null)
                return;

            Image = mediaArtwork.Image;
        }

        public string Path => File.Path;

        public string Title => Item.Name;

        public string SubTitle => Item.Subtitle;

        public string Duration => Item.IsVideo || File.Duration.TotalMilliseconds <= 0
            ? ""
            : FormatHelper.FormatTimeToDisplayMillis(File.Duration);

        // Shown while there is no artwork (and always for video).
        public string Glyph => Item.IsVideo ? "\uE714" : "\uE8D6";

        public Visibility GlyphVisibility => Image == null ? Visibility.Visible : Visibility.Collapsed;
    }
}