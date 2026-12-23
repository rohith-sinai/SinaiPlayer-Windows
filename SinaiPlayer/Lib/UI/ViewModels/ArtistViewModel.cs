using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services.Rest;
using SinaiPlayer.Lib.Utils;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.UI;
using Windows.UI.Xaml.Media.Imaging;

namespace SinaiPlayer.Lib.UI.ViewModels
{
    public sealed partial class ArtistViewModel : BaseViewModel
    {
        public Artist Item { get; }

        private bool isHovered;

        public ArtistViewModel(Artist Artist)
        {
            Item = Artist;
        }

        private List<BitmapImage> images = new List<BitmapImage>();

        private MediaArtwork artwork;

        private BitmapImage image;

        private Color paletteColor = Colors.Transparent;

        private string bio;

        private AudioDbArtist details;

        public MediaArtwork Artwork
        {
            get => artwork;

            private set
            {
                artwork = value;
                Notify();
            }
        }

        public Color PaletteColor
        {
            get => paletteColor;

            private set
            {
                paletteColor = value;
                Notify();
            }
        }

        public string Bio
        {
            get => bio;

            private set
            {
                bio = value;
                Notify();
            }
        }
         
        public AudioDbArtist Details
        {
            get => details;

            private set
            {
                details = value;
                Notify();
            }
        }

        public BitmapImage Image
        {
            get => image;

            private set
            {
                image = value;
                Notify();
            }
        }

        public List<BitmapImage> Images
        {
            get => images;

            private set
            {
                images = value;
                Notify();
            }
        }

        public async Task LoadArtworkAsync()
        {
            if (!PreferenceUtils.GetIsEnabledFetchMetadata())
                return;

            if (isArtworkLoaded)
                return;

            isArtworkLoaded = true;


            if (Title == LocalizationHelper.GetString("UnknownArtist"))
                return;

            // TheAudioDB thumb (cached as the artist's cover.jpg, so this is a disk read after the first time).
            var mediaArtwork = await TheAudioDbService.Instance.GetArtistThumbAsync(Item.Id, Item.Name);

            if (mediaArtwork == null)
                return;

            //Artwork = mediaArtwork;

            Image = mediaArtwork.Image;

            if (mediaArtwork.Image != null)
                PaletteColor = mediaArtwork.Palette;
        }

        public async Task LoadInfoAsync(bool fetchImages)
        {
            if (!PreferenceUtils.GetIsEnabledFetchMetadata() ||PreferenceUtils.GetFetchMetadataApiKey() == null || PreferenceUtils.GetFetchMetadataApiKey() == "")
                return;

            // Already loaded everything this caller needs.
            if (isInfoLoaded && (!fetchImages || areImagesLoaded))
                return;


            if (Title == LocalizationHelper.GetString("UnknownArtist"))
                return;

            var details = await TheAudioDbService.Instance.GetArtistAsync(
                Item.Id, Item.Name, fetchImages ? AudioDbImages.All : AudioDbImages.None);

            if (details == null)
                return;

            Details = details;
            Bio = details.GetBiography();
            isInfoLoaded = true;

            if (fetchImages)
            {
                Images = details.Artworks
                    .Where(a => a.Image != null)
                    .Select(a => a.Image)
                    .ToList();

                areImagesLoaded = true;
            }
        }

        private bool isArtworkLoaded;

        private bool isInfoLoaded;

        private bool areImagesLoaded;

        public string Id => Item.Id;

        public string Title => string.IsNullOrEmpty(Item.Name) ? LocalizationHelper.GetString("UnknownArtist") : Item.Name;

        public string SubTitle => string.IsNullOrWhiteSpace(Item.Songs.FirstOrDefault().Genres.FirstOrDefault()) ? LocalizationHelper.GetString("Unknown") : Item.Songs.FirstOrDefault().Genres.FirstOrDefault();

        public double OverlayOpacity => isHovered ? 0.5 : 0;

        public bool IsHovered
        {
            get => isHovered;

            set
            {
                isHovered = value;

                Notify();

                Notify(nameof(OverlayOpacity));
            }
        }
    }
}