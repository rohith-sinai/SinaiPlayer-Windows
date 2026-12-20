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
    public sealed partial class AlbumInfoDialogContent : UserControl
    {
        private string albumId;

        public AlbumInfoDialogContent(string id)
        {
            this.InitializeComponent();

            this.albumId = id;
            LoadData();
        }

        private async void LoadData()
        {
            try
            {
                var vm = LibraryRepository.AlbumItems.First(x => x.Id == albumId);

                await vm.LoadInfoAsync();

                if (vm.Bio != null && vm.Bio != "")
                {
                    TextBlock_Bio.Text = vm.Bio;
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
