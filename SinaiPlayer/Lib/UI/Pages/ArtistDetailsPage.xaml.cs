using Microsoft.Graphics.Canvas.Effects;
using SinaiPlayer.Lib.Helpers;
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
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.UI.Pages
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ArtistDetailsPage : Page
    {
        private const double HeaderMaxSize = 300;
        private const double HeaderMinSize = 200;
        private const double ArtworkMaxSize = 200;
        private const double ArtworkMinSize = 100;

        private const double HeaderShrinkRange = HeaderMaxSize - HeaderMinSize;
        private const double ArtworkShrinkRange = ArtworkMaxSize - ArtworkMinSize;

        private string artistId;
        private string artistName;

        public ObservableCollection<AlbumViewModel> AlbumItems { get; }
            = new ObservableCollection<AlbumViewModel>();
        public ObservableCollection<SongViewModel> SongItems { get; }
            = new ObservableCollection<SongViewModel>();
        private MediaPlayerService Player => MediaPlayerService.Instance;

        private double infoFullHeight = 0;

        public ArtistDetailsPage()
        {
            InitializeComponent();
            PlayButtonTextBlock.Text = LocalizationHelper.GetString("Play");
            ShuffleButtonTextBlock.Text = LocalizationHelper.GetString("Shuffle");
            AddToPlaylistButtonTextBlock.Text = LocalizationHelper.GetString("Add");
            DeleteButtonTextBlock.Text = LocalizationHelper.GetString("Delete");

            SectionHeaderTextBlock_Albums.Text = LocalizationHelper.GetString("Albums");
            SectionHeaderTextBlock_Songs.Text = LocalizationHelper.GetString("Songs");  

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
                this.artistId = id;
                LoadListViewData();
            }
        }

        private async void LoadListViewData()
        {
            try
            {
                var vm = LibraryRepository.ArtistItems
                    .First(x => x.Id == artistId);

                this.artistName = vm.Title;
                Title_TextBlock.Text = vm.Title;
                SubTitle_TextBlock.Text = vm.SubTitle;


                foreach (var a in vm.Item.Albums)
                {
                    AlbumItems.Add(new AlbumViewModel(a));
                }

                foreach (var a in vm.Item.Songs)
                {
                    SongItems.Add(new SongViewModel(a));
                }


                var albumGridViewItems = AlbumItems 
                    .OrderByDescending(x => x.Year)
                    .ToList();

                var songsListViewItems = SongItems
                    .OrderByDescending(x => x.Year)
                    .Take(6)
                    .ToList();

                Albums_GridView.Items = albumGridViewItems;
                Songs_ListView.ItemsSource = songsListViewItems;

                await vm.LoadArtworkAsync();

                CoverArtImage.ImageSource = vm.Image; 
                BackgroundArtImage.Source = vm.Image; 

                if (vm.PaletteColor != Colors.Transparent)
                {
                    var brush = new SolidColorBrush();
                    brush.Color = vm.PaletteColor;
                    PaletteView.Fill = brush;
                }

                await vm.LoadInfoAsync(false);

                if (vm.Bio != null && vm.Bio != "")
                { 
                    TextBlock_Bio.Text = vm.Bio;
                    VerifiedBadgeIcon.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                DialogUtils.Show_CantFindDialog(LocalizationHelper.GetString("Artist"));
            }
            
        }

        private void BodyScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            double offset = BodyScrollViewer.VerticalOffset;

            double clampedHeader = Math.Max(0, Math.Min(offset, HeaderShrinkRange));
            double clampedArtwork = Math.Max(0, Math.Min(offset, ArtworkShrinkRange));

            // 0.0 at the top -> 1.0 once the header is fully shrunk
            double progressHeader = clampedHeader / HeaderShrinkRange;

            // --- Shrink header + artwork ---
            AppBarHost.Height = HeaderMaxSize - clampedHeader;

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

        private void AlbumGridView_ItemClickEvent(object sender, AlbumViewModel item)
        {
            NavigationUtils.Navigate_AlbumDetailsPage(item.Id);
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

        private void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            DialogUtils.Show_DeleteMediaFilesDialog(songs, "Artist");
        }

        private void SectionButton_Songs_Click(object sender, RoutedEventArgs e)
        {
            var section = new ExpandedSection
            {
                Id = artistId,
                Name = artistName,
                OptIn = "songs"
            };

            NavigationUtils.Navigate_ArtistDetailsExpandedSectionPage(section);
        }

        private void SectionButton_Albums_Click(object sender, RoutedEventArgs e)
        {
            var section = new ExpandedSection
            {
                Id = artistId,
                Name = artistName,
                OptIn = "albums"
            };

            NavigationUtils.Navigate_ArtistDetailsExpandedSectionPage(section);
        }

        private async void SongAdapter_ItemClickEvent(object sender, SongViewModel e)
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
            DialogUtils.Show_ArtistInfoDialog(artistId);
        }
    }
}
