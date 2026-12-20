using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace SinaiPlayer.Lib.UI.Adapters
{
    public sealed partial class SongAdapter2 : UserControl
    {
        public event EventHandler<SongViewModel> ItemClickEvent;

        private MediaPlayerService Player => MediaPlayerService.Instance;

        Color AccentColor = (Color)Application.Current.Resources["SystemAccentColor"];

        Color SecondaryColor = (Color)Application.Current.Resources["SystemBaseHighColor"];

        public static readonly DependencyProperty ShowAlbumInsteadOfSubTitleProperty =
            DependencyProperty.Register(
                nameof(ShowAlbumInsteadOfSubTitle),
                typeof(bool),
                typeof(SongAdapter2),
                new PropertyMetadata(false, OnShowAlbumInsteadOfSubTitleChanged));

        public bool ShowAlbumInsteadOfSubTitle
        {
            get => (bool)GetValue(ShowAlbumInsteadOfSubTitleProperty);
            set => SetValue(ShowAlbumInsteadOfSubTitleProperty, value);
        }

        private static void OnShowAlbumInsteadOfSubTitleChanged(
            DependencyObject d,
            DependencyPropertyChangedEventArgs e)
        {
            if (d is SongAdapter2 adapter)
                adapter.UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            bool show = ShowAlbumInsteadOfSubTitle;

            SubTitleTextBlock.Visibility = show
                ? Visibility.Collapsed
                : Visibility.Visible;

            AlbumTextBlock.Visibility = show
                ? Visibility.Visible
                : Visibility.Collapsed;
        }


        public SongAdapter2()
        {
            this.InitializeComponent();

            PlayMenuFlyoutSubItem.Text = LocalizationHelper.GetString("Play");
            PlayNowMenuFlyoutItem.Text = LocalizationHelper.GetString("Now");
            PlayNextMenuFlyoutItem.Text = LocalizationHelper.GetString("Next");
            PlayLastMenuFlyoutItem.Text = LocalizationHelper.GetString("Last");
            AddToPlaylistMenuFlyoutItem.Text = LocalizationHelper.GetString("AddToPlaylist");
            ShowArtistMenuFlyoutItem.Text = LocalizationHelper.GetString("ShowArtist");
            ShowAlbumMenuFlyoutItem.Text = LocalizationHelper.GetString("ShowAlbum");
            EditMenuFlyoutItem.Text = LocalizationHelper.GetString("Edit");
            InfoMenuFlyoutItem.Text = LocalizationHelper.GetString("Info");
            DeleteMenuFlyoutItem.Text = LocalizationHelper.GetString("Delete");

            this.DataContextChanged += Adapter_DataContextChanged;
            Player.PropertyChanged += PlayerPropertyChanged;
        }


        private void PlayerPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(Player.CurrentMedia):
                    UpdateTextColors();
                    break;
                case nameof(Player.QueueChanged):
                    UpdateTextColors();
                    break;
                case nameof(Player.IsPlaying):

                    break;
            }
        }

        private void UpdateTextColors()
        {
            if (this.DataContext is SongViewModel vm)
            {
                var item = Player.CurrentMedia;

                if (item != null && item.Id == vm.Id)
                {
                    TitleTextBlock.Foreground = new SolidColorBrush { Color = AccentColor };
                }
                else
                {
                    TitleTextBlock.Foreground = new SolidColorBrush { Color = SecondaryColor };
                }
            }

        }

        private async void Adapter_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        { 
            Bindings.Update();
            UpdateTextColors();

            if (DataContext is SongViewModel vm)
            {
                await vm.LoadArtworkAsync();
            }
        }

        private void Item_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            VisualStateManager.GoToState(this, "HoverState", true);
        }

        private void Item_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            VisualStateManager.GoToState(this, "NormalState", true);
        }

        private void Item_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            // The sender is the framework element containing the data context
            if (sender is FrameworkElement element && element.DataContext is SongViewModel clickedItem)
            {
                ItemClickEvent?.Invoke(sender, clickedItem);
            }
        }

        private async void Play_HoverButton_Click(object sender, RoutedEventArgs e)
        {
            if (this.DataContext is SongViewModel vm)
            {
                List<MediaFile> queue = new List<MediaFile> { vm.Item };
                await Player.SetQueueAsync(queue);
            }
        }

        private void AddToPlaylist_HoverButton_Click(object sender, RoutedEventArgs e)
        {
            if (this.DataContext is SongViewModel vm)
            {
                if (vm is null)
                    return;

                var song = vm.Item;

                if (song is null)
                    return;

                List<MediaFile> items = new List<MediaFile> { song };

                DialogUtils.Show_AddMediaFilesToPlaylistDialog(items);
            }
        }

        private async void PlayNow_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    List<MediaFile> queue = new List<MediaFile> { song };
                    await MediaPlayerService.Instance.SetQueueAsync(queue);
                }
            }
        }

        private void PlayNext_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    MediaPlayerService.Instance.PlayNext(song);
                }
            }
        }

        private void PlayLast_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    MediaPlayerService.Instance.AddQueueItemLast(song);
                }
            }
        }

        private void AddToPlaylist_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    List<MediaFile> items = new List<MediaFile> { song };

                    DialogUtils.Show_AddMediaFilesToPlaylistDialog(items);
                }
            }
        }

        private void ShowArtist_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    NavigationUtils.Navigate_ArtistDetailsPage(song.AlbumArtistId);
                }
            }
        }

        private void ShowAlbum_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    if (clickedItem is null)
                        return;

                    var song = clickedItem.Item;

                    if (song is null)
                        return;

                    NavigationUtils.Navigate_AlbumDetailsPage(song.AlbumId);
                }
            }
        }

        private void Properties_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    DialogUtils.Show_SongInfoDialog(clickedItem.Item);
                }
            }
        }

        private void Edit_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    DialogUtils.Show_EditSongTagsDialog(clickedItem.Item);
                }
            }
        }

        private void Delete_FlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            // 1. Get the clicked menu item
            if (sender is MenuFlyoutItem menuItem)
            {
                // 2. Locate the flyout container targeting the row
                if (menuItem.DataContext is SongViewModel clickedItem)
                {
                    List<MediaFile> items = new List<MediaFile> { clickedItem.Item };
                    DialogUtils.Show_DeleteMediaFilesDialog(items, "Song");
                }
            }
        }
    }
}
