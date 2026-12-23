using SinaiPlayer.Lib.Enums;
using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Loaders;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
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
    public sealed partial class FoldersPage : Page
    {
        public ObservableCollection<FolderViewModel> FolderItems { get; }
            = new ObservableCollection<FolderViewModel>();

        public FoldersPage()
        {
            this.InitializeComponent();
            Loaded += Page_Loaded;
            Unloaded += Page_Unloaded;

            EmptyView_Title.Text = LocalizationHelper.GetString("EmptyViewTitle");
            EmptyView_SubTitle.Text = LocalizationHelper.Format("EmptyViewSubTitle", LocalizationHelper.GetString("Folders").ToLower());
            ChooseFoldersButton.Content = LocalizationHelper.GetString("ImportFolders");

            LargeTitle.Text = LocalizationHelper.GetString("Folders");
            AddFolderButtonTextBlock.Text = LocalizationHelper.GetString("AddFolder");
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            // Rebuild the page after navigation/startup so data that was loaded
            // after the page constructor is reflected immediately.
            ApplySortOrder(PreferenceUtils.GetVideosSortsOrder());
            //Init_SortOptionsAndShuffleButton_UI();
            InitContent();

           //LibraryRepository.VideoItems.CollectionChanged -= Repository_CollectionChanged;
           //LibraryRepository.VideoItems.CollectionChanged += Repository_CollectionChanged;
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
           // LibraryRepository.VideoItems.CollectionChanged -= Repository_CollectionChanged;
        }

        private void Repository_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            ApplySortOrder(PreferenceUtils.GetVideosSortsOrder()); 
            InitContent();
        }

        private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(SortComboBox.SelectedItem is SortOptionItem selected))
                return;

            PreferenceUtils.SetFoldersSortOrder(selected.Value);
            ApplySortOrder(selected.Value);
        }

        public void ApplySortOrder(SortOption option)
        {
            foreach (var folder in FoldersLoader.LoadRootFolders(option))
            {
                FolderItems.Add(new FolderViewModel(folder));
            }

            FoldersListView.ItemsSource = FolderItems.ToList();
        }

        private void InitContent()
        {
            ContentView.Visibility = LibraryRepository.MediaFiles.Count != 0 ?
              Visibility.Visible : Visibility.Collapsed;

            EmptyView.Visibility = LibraryRepository.MediaFiles.Count == 0 ?
                Visibility.Visible : Visibility.Collapsed;
        }

        private void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            FolderManager.OpenFolderPicker(sender, e);
        }
    }
}
