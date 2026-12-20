using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Foundation.Collections;
using SinaiPlayer.Lib.Helpers;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.UI.Pages
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class AlbumDetailsPage : Page
    {
        private string albumId;

        private const double HeaderMaxSize = 300;
        private const double HeaderMinSize = 200;
        private const double ArtworkMaxSize = 200;
        private const double ArtworkMinSize = 100;

        private const double HeaderShrinkRange = HeaderMaxSize - HeaderMinSize;
        private const double ArtworkShrinkRange = ArtworkMaxSize - ArtworkMinSize;

        private Album album;
        public ObservableCollection<SongViewModel> SongItems { get; } 
            = new ObservableCollection<SongViewModel>();

        private MediaPlayerService Player => MediaPlayerService.Instance;

        private double infoFullHeight = 0;
        public AlbumDetailsPage()
        {
            InitializeComponent();

            PlayButtonTextBlock.Text = LocalizationHelper.GetString("Play");
            ShuffleButtonTextBlock.Text = LocalizationHelper.GetString("Shuffle");
            AddToPlaylistButtonTextBlock.Text = LocalizationHelper.GetString("Add");
            EditButtonTextBlock.Text = LocalizationHelper.GetString("Edit");
            DeleteButtonTextBlock.Text = LocalizationHelper.GetString("Delete");

            InfoContainer.SizeChanged += (s, e) =>
            {
                // Re-measure only when the width changed (text wrapping changes the height)
                if (e.PreviousSize.Width != e.NewSize.Width)
                    infoFullHeight = 0;
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
             
            if (e.Parameter is string id)
            {
                this.albumId = id;
                LoadListViewData(id);
            }
        }

        private async void LoadListViewData(string id)
        {
            try
            {
                var vm = LibraryRepository.AlbumItems.First(x => x.Id == id);
                this.album = vm.Item;

                Title_TextBlock.Text = vm.Title;
                SubTitle_TextBlock.Text = vm.SubTitle;


                foreach (var song in vm.Item.Songs)
                {
                    SongItems.Add(new SongViewModel(song));
                }

                Songs_ListView.ItemsSource = SongItems.ToList();

                await vm.LoadArtworkAsync();
                CoverArtImage.Source = vm.Image;
                if (vm.PaletteColor != Colors.Transparent)
                {
                    //BackgroundBrush.TintColor = vm.PaletteColor;
                    //BackgroundBrush.TintOpacity = 0.5;
                    SolidColorBrush brush = new SolidColorBrush();
                    brush.Color = vm.PaletteColor;
                    PaletteView.Fill = brush;
                }

                await vm.LoadInfoAsync();

                if (vm.Bio != null && vm.Bio != "")
                {
                    TextBlock_Bio.Text = vm.Bio;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                DialogUtils.Show_CantFindDialog(LocalizationHelper.GetString("Album"));
            }
        }

        private void BodyScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            double offset = BodyScrollViewer.VerticalOffset;

            // Only the first `ShrinkRange` pixels of scrolling affect the header.
            // Past that, the header simply stays pinned at its minimum size.
            double clampedHeader = Math.Max(0, Math.Min(offset, HeaderShrinkRange));
            double clampedArtwork = Math.Max(0, Math.Min(offset, ArtworkShrinkRange));

            // 0.0 at the top -> 1.0 once fully shrunk
            double progressHeader = clampedHeader / HeaderShrinkRange;
            double progressArtwork = clampedHeader / ArtworkShrinkRange;

            // --- Shrink the album art: 300x300 down to 100x100 ---
            double newHeaderSize = HeaderMaxSize - clampedHeader;
            AppBarHost.Height = newHeaderSize;

            double newArtworkSize = ArtworkMaxSize - clampedArtwork;
            ArtworkBorder.Width = newArtworkSize;
            ArtworkBorder.Height = newArtworkSize;

            // --- Fade out + collapse the bio ---
            if (infoFullHeight <= 0 && InfoContainer.ActualWidth > 0)
            {
                TextBlock_Bio.Measure(new Size(InfoContainer.ActualWidth, double.PositiveInfinity));
                infoFullHeight = TextBlock_Bio.DesiredSize.Height;
            }

            InfoContainer.Opacity = Math.Max(0, 1 - progressHeader * 1.5);

            double newInfoHeight = infoFullHeight * (1 - progressHeader);
            InfoContainer.Height = newInfoHeight;

            InfoContainer.Clip = new RectangleGeometry
            {
                Rect = new Rect(0, 0, InfoContainer.ActualWidth, newInfoHeight)
            };
        }

        private async void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            await Player.SetQueueAsync(songs, 0, true);
        }

        private async void ShuffleButton_Click(object sender, RoutedEventArgs e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            await Player.SetQueueAsync(songs, 0, false);
            Player.SetShuffle(true);
            Player.Play();
        }

        private void AddToPlaylistButton_Click(object sender, RoutedEventArgs e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            DialogUtils.Show_AddMediaFilesToPlaylistDialog(songs);
        }

        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            DialogUtils.Show_EditAlbumTagsDialog(album);
        }

        private void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            DialogUtils.Show_DeleteMediaFilesDialog(songs, "Album");
        }

        private void SubTitle_TextBlock_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (SongItems.Count == 0)
                return;

            var song = SongItems.FirstOrDefault();

            if (song is null)
                return;
             
            NavigationUtils.Navigate_ArtistDetailsPage(song.AlbumArtistId);
        }

        private async void Adapter_ItemClickEvent(object sender, SongViewModel e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            int index = songs.FindIndex(x => x.Id == e.Id);

            await Player.SetQueueAsync(songs, index);
        }

        private void BioButton_Click(object sender, RoutedEventArgs e)
        {
            DialogUtils.Show_AlbumInfoDialog(albumId);
        }

        private void ShowArtistButton_Click(object sender, RoutedEventArgs e)
        {
            NavigationUtils.Navigate_ArtistDetailsPage(album.ArtistId);
        }
    }
}
