using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Repos;
using SinaiPlayer.Lib.Utils;
using System; 
using System.Diagnostics; 
using System.Linq; 
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SinaiPlayer.Lib.Dialogs
{
    public sealed partial class ArtistInfoDialogContent : UserControl
    {
        private string artistId;

        private bool isLoading;

        public ArtistInfoDialogContent(string id)
        {
            InitializeComponent();

            this.artistId = id;
            LoadData();
        }
         

        private async void LoadData()
        {
            try
            {
                isLoading = true;

                var vm = LibraryRepository.ArtistItems.First(x => x.Id == artistId);  

                await vm.LoadInfoAsync(true);

                if (vm.Bio != null && vm.Bio != "")
                {
                    TextBlock_Bio.Text = vm.Bio; 
                }

                if (vm.Images != null && vm.Images.Count != 0)
                {
                    ImagesContainer.Visibility = Visibility.Visible;
                    ImagesCarousel.ItemsSource = vm.Images;
                }

                MainContent.Visibility = Visibility.Visible;
                Placeholder.Visibility = Visibility.Collapsed;

            }
            catch (Exception ex)
            { 
                Debug.WriteLine(ex);
                DialogUtils.Show_CantFindDialog(LocalizationHelper.GetString("About"));
            }
             

        }
    }
}
