using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace SinaiPlayer.Lib.UI.Pages
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ArtistDetailsExpandedSectionPage : Page
    {
        private ExpandedSection data;
        public ObservableCollection<AlbumViewModel> AlbumItems { get; }
            = new ObservableCollection<AlbumViewModel>();
        public ObservableCollection<SongViewModel> SongItems { get; }
            = new ObservableCollection<SongViewModel>();

        private MediaPlayerService Player => MediaPlayerService.Instance;

        public ArtistDetailsExpandedSectionPage()
        {
            this.InitializeComponent();
            LargeTitle.Text = LocalizationHelper.GetString("Artist");
        }
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is ExpandedSection sec)
            {
                this.data = sec;
                LoadContent();
            }

        }

        private void LoadContent()
        {
            switch (data.OptIn)
            {
                case "songs":
                    LargeTitle.Text = LocalizationHelper.GetString("Songs");
                    Songs_ListView.Visibility = Visibility.Visible;
                    break;

                case "albums":
                    LargeTitle.Text = LocalizationHelper.GetString("Albums");
                    Albums_GridView.Visibility = Visibility.Visible;
                    break;
            }

            var vm = LibraryRepository.ArtistItems
                    .First(x => x.Id == data.Id);
             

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
                .ToList();

            Albums_GridView.Items = albumGridViewItems;
            Songs_ListView.ItemsSource = songsListViewItems;
        }

        private async void SongsListView_ItemClickEvent(object sender, SongViewModel e)
        {
            var songs = new List<MediaFile>();

            foreach (var s in SongItems)
            {
                songs.Add(s.Item);
            }

            int index = songs.FindIndex(x => x.Id == e.Id);

            await Player.SetQueueAsync(songs, index);
        }

        private void AlbumsGridView_ItemClickEvent(object sender, AlbumViewModel item)
        {
            NavigationUtils.Navigate_AlbumDetailsPage(item.Id);
        }
    }
}
