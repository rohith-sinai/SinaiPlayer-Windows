using SinaiPlayer.Lib.Enums;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using SinaiPlayer.Lib.Utils.Groups;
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

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.UI.Pages
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ArtistsPage : Page
    {
        private readonly CollectionViewSource _groupedSource = new CollectionViewSource { IsSourceGrouped = true };

        public ArtistsPage()
        {
            InitializeComponent();

            Loaded += ArtistsPage_Loaded; 
        }

        private void ArtistsPage_Loaded(object sender, RoutedEventArgs e)
        {
            // The page can be constructed before the library finishes populating.
            // Rebuild the view when the cached page becomes visible.
            ApplySortOrder(PreferenceUtils.GetArtistsSortOrder());
        }

        public void ApplySortOrder(SortOption option)
        {
            var artists = LibraryRepository.ArtistItems.ToList();

            var groups = artists
                .GroupBy(vm => SortGroupingHelper.GetLetterKey(vm.Item.Name))
                .Select(g => new ArtistGroup(g.Key, g.OrderBy(vm => vm.Title, StringComparer.OrdinalIgnoreCase)))
                .ToList();

            groups.Sort((a, b) => SortGroupingHelper.CompareTextKeys((string)a.Key, (string)b.Key));

            _groupedSource.Source = groups;

            GroupedGridView.Items = _groupedSource.View; 
            GroupedGridView.ZoomedOutItems = _groupedSource.View.CollectionGroups;
        }

        private void GridView_ItemClickEvent(object sender, ArtistViewModel item)
        {
            NavigationUtils.Navigate_ArtistDetailsPage(item.Id);
        }
    }
}
