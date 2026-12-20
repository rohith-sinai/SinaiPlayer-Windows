using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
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

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace SinaiPlayer.Lib.UI.Lists
{
    public sealed partial class SongsHorizontalScrollListView : UserControl
    {
        private MediaPlayerService Player => MediaPlayerService.Instance;

        public static readonly DependencyProperty ItemsProperty =
            DependencyProperty.Register(nameof(Items), typeof(List<SongViewModel>), typeof(SongsHorizontalScrollListView), new PropertyMetadata(new List<SongViewModel>()));

        public List<SongViewModel> Items
        {
            get => (List<SongViewModel>)GetValue(ItemsProperty);
            set => SetValue(ItemsProperty, value);
        }

        public static readonly DependencyProperty ShowAlbumProperty =
    DependencyProperty.Register(nameof(ShowAlbum), typeof(bool), typeof(SongsHorizontalScrollListView), new PropertyMetadata(false));

        public bool ShowAlbum
        {
            get => (bool)GetValue(ShowAlbumProperty);
            set => SetValue(ShowAlbumProperty, value);
        }

        public SongsHorizontalScrollListView()
        {
            this.InitializeComponent();
        }

        private async void SongAdapter_ItemClickEvent(object sender, SongViewModel vm)
        {
            if (vm is null)
                return;

            var song = vm.Item;

            if (song is null)
                return;

            var songs = Items
                    .Where(s => s.Item != null)
                    .Select(s => s.Item)
                    .ToList();

            if (songs is null)
                return;

            int index = songs.FindIndex(x => x.Id == song.Id);

            if (index < 0)
                return;

            await Player.SetQueueAsync(songs, index);
        }
    }
}
