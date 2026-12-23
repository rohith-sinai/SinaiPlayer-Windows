using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Loaders;
using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.UI.ViewModels;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel;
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
    public sealed partial class SettingsPage : Page
    {
        private bool IsFetchMetadataEnabled = PreferenceUtils.GetIsEnabledFetchMetadata();
        private bool IsNowPlayingSlideshowEnabled = PreferenceUtils.GetIsEnabledNowPlayingSlideshow();
        private bool IsNowPlayingPauseOnBackEnabled = PreferenceUtils.GetIsEnabledNowPlayingPauseOnBack();


        public ObservableCollection<FolderViewModel> FolderItems { get; }
            = new ObservableCollection<FolderViewModel>();

        public SettingsPage()
        {
            this.InitializeComponent();
            Loaded += SettingsPage_Loaded;
            Unloaded += SettingsPage_Unloaded;

            LargeTitle.Text = LocalizationHelper.GetString("Settings"); 
            GeneralTextBlock.Text = LocalizationHelper.GetString("General");
            SettingsExpanded_MediaFolders.Header = LocalizationHelper.GetString("SettingsExpandedMediaFoldersHeader");
            SettingsExpanded_MediaFolders.Description = LocalizationHelper.GetString("SettingsExpandedMediaFoldersDescription");
            AddFolderButton.Content = LocalizationHelper.GetString("AddFolder");

            SettingsCard_FetchMetadata.Header = LocalizationHelper.GetString("SettingsCardFetchMetadataHeader");
            SettingsCard_FetchMetadataDescription.Text = LocalizationHelper.GetString("SettingsCardFetchMetadataDescription");

            ManageApiKeyButton.Content = LocalizationHelper.GetString("ManageApiKey");
            SettingsCard_StartupTab.Header = LocalizationHelper.GetString("SettingsCardStartupTab");
            StartupTabComboBoxItem_LastClosed.Content = LocalizationHelper.GetString("LastClosed");
            StartupTabComboBoxItem_Music.Content = LocalizationHelper.GetString("Music");
            StartupTabComboBoxItem_Videos.Content = LocalizationHelper.GetString("Videos");
            StartupTabComboBoxItem_Playlists.Content = LocalizationHelper.GetString("Playlists");

            SettingsCard_RememberQueue.Header = LocalizationHelper.GetString("SettingsCardRememberQueue"); 

            NowPlayingTextBlock.Text = LocalizationHelper.GetString("NowPlaying");
            SettingsCard_ArtistSlideshow.Header = LocalizationHelper.GetString("SettingsCardArtistSlideshowHeader");
            SettingsCard_PauseOnBack.Header = LocalizationHelper.GetString("SettingsCardPauseOnBackHeader");

            KeyboardShortcutsTextBlock.Text = LocalizationHelper.GetString("KeyboardShortcuts");
            KSSkipSecondsComboBoxItem_5seconds.Content = LocalizationHelper.Format("CustomSeconds", "5");
            KSSkipSecondsComboBoxItem_10seconds.Content = LocalizationHelper.Format("CustomSeconds", "10");
            KSSkipSecondsComboBoxItem_15seconds.Content = LocalizationHelper.Format("CustomSeconds", "15"); 
            KSSkipSecondsComboBoxItem_30seconds.Content = LocalizationHelper.Format("CustomSeconds", "30");
            KSSkipSecondsComboBoxItem_60seconds.Content = LocalizationHelper.Format("CustomSeconds", "60");

            SettingsCard_KSSkipSeconds.Header = LocalizationHelper.GetString("SettingsCardKeyboardArrowSkipSeconds");
            SettingsCard_KSVolumePercentage.Header = LocalizationHelper.GetString("SettingsCardKeyboardArrowVolumePercentage");

            ClearCache_Button.Content = LocalizationHelper.GetString("ClearCache");
            SendFeedbackButton.Content = LocalizationHelper.GetString("SendFeedback");
            GetSourceCodeButton.Content = LocalizationHelper.GetString("GetSourceCode");

            AboutTextBlock.Text = LocalizationHelper.GetString("About");
            SettingsExpander_About.Header = LocalizationHelper.GetString("AppName");
            SettingsExpander_About.Description = LocalizationHelper.GetString("SettingsExpanderAboutDescription");
        }

        private void SettingsPage_Unloaded(object sender, RoutedEventArgs e)
        {
             
        }

        private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
        {
            LoadContent();

            foreach (var folder in FoldersLoader.LoadRootFolders())
            {
                FolderItems.Add(new FolderViewModel(folder));
            }

            SettingsExpanded_MediaFolders.ItemsSource = FolderItems.ToList();
        }
         

        private void LoadContent()
        { 
            try
            {
                FetchMetadataToggleButton.IsOn = IsFetchMetadataEnabled;
                NowPlayingArtistSlideshowToggleButton.IsOn = IsNowPlayingSlideshowEnabled;
                NowPlayingPauseOnBackToggleButton.IsOn = IsNowPlayingPauseOnBackEnabled;
                LoadStarupTab();
                LoadKSSkipSeconds();
                LoadKSVolumePercentage();
                VersionTextBlock.Text = GetAppVersionString();
            }
            catch(Exception ex)
            {
                
            }
        }

        private void LoadStarupTab()
        {
            switch (PreferenceUtils.GetStartupTab())
            {
                case "Music":
                    StartupTabComboBox.SelectedIndex = 1;
                    break;
                case "Videos":
                    StartupTabComboBox.SelectedIndex = 2;
                    break;
                case "Playlists":
                    StartupTabComboBox.SelectedIndex = 3;
                    break;
                case "Folders":
                    StartupTabComboBox.SelectedIndex = 4;
                    break;
                default:
                    StartupTabComboBox.SelectedIndex = 0;
                    break;
            }
        }

        private void LoadKSSkipSeconds()
        {
            switch (PreferenceUtils.GetKSSkipSeconds())
            { 
                case 10:
                    KSSkipSecondsComboBox.SelectedIndex = 1;
                    break;
                case 15:
                    KSSkipSecondsComboBox.SelectedIndex = 2;
                    break;
                case 30:
                    KSSkipSecondsComboBox.SelectedIndex = 3;
                    break;
                case 60:
                    KSSkipSecondsComboBox.SelectedIndex = 4;
                    break;
                case 5:
                default:
                    KSSkipSecondsComboBox.SelectedIndex = 0;
                    break;
            }
        }

        private void LoadKSVolumePercentage()
        {
            switch (PreferenceUtils.GetKSVolumePercentage())
            { 
                case 5:
                    KSVolumePercentageComboBox.SelectedIndex = 1;
                    break;
                case 10:
                    KSVolumePercentageComboBox.SelectedIndex = 2;
                    break;
                case 20:
                    KSVolumePercentageComboBox.SelectedIndex = 3;
                    break;
                case 30:
                    KSVolumePercentageComboBox.SelectedIndex = 4;
                    break;
                case 50:
                    KSVolumePercentageComboBox.SelectedIndex = 5;
                    break;
                case 1:
                default:
                    KSVolumePercentageComboBox.SelectedIndex = 0;
                    break;
            }
        }

        private void KSVolumePercentageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

            switch (KSVolumePercentageComboBox.SelectedIndex)
            {
                case 0:
                    PreferenceUtils.SetKSVolumePercentage(1);
                    break;

                case 1:
                    PreferenceUtils.SetKSVolumePercentage(5);
                    break;

                case 2: 
                    PreferenceUtils.SetKSVolumePercentage(10);
                    break;

                case 3:
                    PreferenceUtils.SetKSVolumePercentage(20);
                    break;

                case 4:
                    PreferenceUtils.SetKSVolumePercentage(30);
                    break;

                case 5:
                    PreferenceUtils.SetKSVolumePercentage(50);
                    break; 
            }
        }

        private void KSSkipSecondsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

            switch (KSSkipSecondsComboBox.SelectedIndex)
            {
                case 0:
                    PreferenceUtils.SetKSSkipSeconds(5);
                    break;

                case 1:
                    PreferenceUtils.SetKSSkipSeconds(10);
                    break;

                case 2:
                    PreferenceUtils.SetKSSkipSeconds(15);
                    break;

                case 3:
                    PreferenceUtils.SetKSSkipSeconds(30);
                    break;

                case 4:
                    PreferenceUtils.SetKSSkipSeconds(60);
                    break;

                case 5:
                    PreferenceUtils.SetKSSkipSeconds(50);
                    break;
            }
        }

        private void StartupTabComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

            switch (StartupTabComboBox.SelectedIndex)
            {

                case 1:
                    PreferenceUtils.SetStartupTab("Music");
                    break;

                case 2:
                    PreferenceUtils.SetStartupTab("Videos");
                    break;

                case 3:
                    PreferenceUtils.SetStartupTab("Playlists");
                    break;

                case 0:
                default:
                    PreferenceUtils.SetStartupTab("Last");
                    break;
            }
        }

        private void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            FolderManager.OpenFolderPicker(sender, e);
        }

        private void RemoveFolder_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                if (button.Tag is MediaFolder folder)
                {
                    DialogUtils.Show_RemoveFolderDialog(folder);
                }
            }
        }

        private void ManageApiKeyButton_Click(object sender, RoutedEventArgs e)
        {
            DialogUtils.Show_ApiKeyDialog();
        }

        private async void ClearCache_Button_Click(object sender, RoutedEventArgs e)
        {
            await MediaCacheManager.Instance.ClearAllAsync();
        }

        private void SendFeedbackButton_Click(object sender, RoutedEventArgs e)
        {
            DialogUtils.ShowStoreRatingDialog();
        }

        private async void GetSourceCodeButton_Click(object sender, RoutedEventArgs e)
        {
            var uri = new Uri("https://www.github.com/rohith-sinai/SinaiPlayer-Windows");
            await Windows.System.Launcher.LaunchUriAsync(uri);
        }

        private void NowPlayingArtistSlideshowToggleButton_Toggled(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleSwitch toggleSwitch)
            {
                PreferenceUtils.SetNowPlayingSlideshowEnabled(toggleSwitch.IsOn ? true : false);
            }
        }

        private void NowPlayingPauseOnBackToggleButton_Toggled(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleSwitch toggleSwitch)
            {
                PreferenceUtils.SetNowPlayingPauseOnBackEnabled(toggleSwitch.IsOn ? true : false);
            }
        }

        private void FetchMetadataToggleButton_Toggled(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleSwitch toggleSwitch)
            {
                PreferenceUtils.SetFetchMetadataEnabled(toggleSwitch.IsOn ? true : false);
            }
        }

        public string GetAppVersionString()
        {
            var packageId = Package.Current.Id;
            PackageVersion version = packageId.Version;

            return LocalizationHelper.GetString("Version") + $" {version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
        }
    }
}
