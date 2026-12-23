using Windows.UI.Xaml.Media.Imaging;
using SinaiPlayer.Lib.Models;
using System.Linq;
using System.Threading.Tasks;
using Windows.UI;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Services.Requests;
using SinaiPlayer.Lib.Services.Rest;
using SinaiPlayer.Lib.Utils;

namespace SinaiPlayer.Lib.UI.ViewModels
{
    public sealed partial class AlbumViewModel : BaseViewModel
    {
        public Album Item { get; }

        public AlbumViewModel(Album Album)
        {
            Item = Album;
        }

        private bool isWikiLoaded;

        private MediaArtwork artwork;

        private BitmapImage image;

        private Color paletteColor = Colors.Transparent;

        private string bio;

        private AudioDbAlbum details;

        public MediaArtwork Artwork
        {
            get => artwork;

            private set
            {
                artwork = value;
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

        // Everything TheAudioDB knows: Details.Genre, Details.Style, Details.Mood, Details.Label,
        // Details.Score, Details.Back / CdArt / Spine / Case3D (MediaArtwork), Details["anyRawField"] ...
        // Null until LoadInfoAsync has finished (or if the album isn't on TheAudioDB).
        public AudioDbAlbum Details
        {
            get => details;

            private set
            {
                details = value;
                Notify();
            }
        }

        public async Task LoadArtworkAsync()
        {
            if (isArtworkLoaded)
                return;

            isArtworkLoaded = true;

            MediaArtwork mediaArtwork = null;

            // 1) Artwork from the local files first.
            MediaFile firstSong = Item.Songs.FirstOrDefault();

            if (firstSong != null)
            {
                if (PreferenceUtils.GetIsEnabledFetchMetadata() && PreferenceUtils.GetFetchMetadataApiKey() != null && PreferenceUtils.GetFetchMetadataApiKey() != "" && Title != LocalizationHelper.GetString("UnknownAlbum"))
                {
                    var artwork = await TheAudioDbService.Instance.GetAlbumThumbAsync(Item.Id, Item.Name, Item.Artist);

                    if(artwork == null)
                    {
                        var defaultartwork = await new SongThumbnailRequest(firstSong.AlbumId, firstSong.Path).LoadAsync();
                        mediaArtwork = defaultartwork;
                    }
                    else
                    {
                        mediaArtwork = artwork;
                    }
                      
                } 
                else
                {
                    var defaultartwork = await new SongThumbnailRequest(firstSong.AlbumId, firstSong.Path).LoadAsync();
                    mediaArtwork = defaultartwork;
                }


                if (mediaArtwork == null)
                    return;

                //Artwork = mediaArtwork;

                Image = mediaArtwork.Image;

                if (mediaArtwork.Image != null)
                    PaletteColor = mediaArtwork.Palette;
            }
                
        }

        public async Task LoadInfoAsync()
        {
            if (!PreferenceUtils.GetIsEnabledFetchMetadata() || PreferenceUtils.GetFetchMetadataApiKey() == null || PreferenceUtils.GetFetchMetadataApiKey() == "")
                return;

            if (isWikiLoaded)
                return;

            isWikiLoaded = true;

            if (Title == LocalizationHelper.GetString("UnknownAlbum"))
                return;

            var res = await TheAudioDbService.Instance.GetAlbumAsync(Item.Id, Item.Name, Item.Artist);

            if (res == null)
                return;

            Details = res;
            Bio = res.GetDescription();
        }

        private bool isArtworkLoaded;

        private bool isHovered;

        public string Id => Item.Id;

        public string Title => string.IsNullOrEmpty(Item.Name) ? LocalizationHelper.GetString("UnknownAlbum") : Item.Name;

        public string Artist => string.IsNullOrEmpty(Item.Artist) ? LocalizationHelper.GetString("UnknownArtist") : Item.Artist;

        public string Year => Item.Year.ToString() == "0" ? "1990" : Item.Year.ToString();

        public string ArtistId => Item.ArtistId;

        public string SubTitle => $"{Artist} • {Year}";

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