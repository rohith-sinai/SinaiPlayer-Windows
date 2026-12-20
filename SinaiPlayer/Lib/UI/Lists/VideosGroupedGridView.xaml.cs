using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.Services;
using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using SinaiPlayer.Lib.Utils;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.UI.Lists
{
    public sealed partial class VideosGroupedGridView : UserControl
    {
        private MediaPlayerService Player => MediaPlayerService.Instance;
        public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
nameof(Items), typeof(ICollectionView), typeof(VideosGroupedGridView),
new PropertyMetadata(null));

        public static readonly DependencyProperty ZoomedOutItemsProperty = DependencyProperty.Register(
    nameof(ZoomedOutItems), typeof(IObservableVector<object>), typeof(VideosGroupedGridView),
    new PropertyMetadata(null));

        public ICollectionView Items
        {
            get => (ICollectionView)GetValue(ItemsProperty);
            set => SetValue(ItemsProperty, value);
        }

        public IObservableVector<object> ZoomedOutItems
        {
            get => (IObservableVector<object>)GetValue(ZoomedOutItemsProperty);
            set => SetValue(ZoomedOutItemsProperty, value);
        }
        public VideosGroupedGridView()
        {
            InitializeComponent();
        } 
         
        private async void Adapter_ItemClickEvent(object sender, VideoViewModel vm)
        {
            var video = vm?.Item;
            if (video is null) return;

            var groups = Items?.CollectionGroups;
            if (groups is null) return;

            var vms = new List<VideoViewModel>();
            foreach (object groupObj in groups)
            {
                var group = groupObj as ICollectionViewGroup;
                if (group == null) continue;

                foreach (object item in group.GroupItems)
                {
                    if (item is VideoViewModel vvm && vvm.Item != null)
                        vms.Add(vvm);
                }
            }

            if (vms.Count == 0) return;

            var videos = vms.Select(s => s.Item).ToList();
            int index = videos.FindIndex(x => x.Id == video.Id);
            if (index < 0) return;

            await Player.SetQueueAsync(videos, index);
            NavigationUtils.Navigate_NowPlayingPage();
        }
    }
}
