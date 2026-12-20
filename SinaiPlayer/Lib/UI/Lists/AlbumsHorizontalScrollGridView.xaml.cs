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
    public sealed partial class AlbumsHorizontalScrollGridView : UserControl
    {
        public event EventHandler<AlbumViewModel> ItemClickEvent;

        public static readonly DependencyProperty ItemsProperty =
    DependencyProperty.Register(nameof(Items), typeof(List<AlbumViewModel>), typeof(AlbumsHorizontalScrollGridView), new PropertyMetadata(new List<AlbumViewModel>()));

        public List<AlbumViewModel> Items
        {
            get => (List<AlbumViewModel>)GetValue(ItemsProperty);
            set => SetValue(ItemsProperty, value);
        }

        public static readonly DependencyProperty ShowYearProperty =
    DependencyProperty.Register(nameof(ShowYear), typeof(bool), typeof(AlbumsHorizontalScrollGridView), new PropertyMetadata(false));

        public bool ShowYear
        {
            get => (bool)GetValue(ShowYearProperty);
            set => SetValue(ShowYearProperty, value);
        }


        public AlbumsHorizontalScrollGridView()
        {
            this.InitializeComponent();
        }

        private void GridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is AlbumViewModel vm)
            {
                ItemClickEvent?.Invoke(sender, vm);
            }
        }
    }
}
