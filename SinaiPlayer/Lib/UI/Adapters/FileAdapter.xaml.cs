using SinaiPlayer.Lib.UI.ViewModels;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Data;

namespace SinaiPlayer.Lib.UI.Adapters
{
    public sealed partial class FileAdapter : UserControl
    {
        public FileViewModel ViewModel => DataContext as FileViewModel;

        public FileAdapter()
        {
            this.InitializeComponent();

            DataContextChanged += (s, e) => Bindings.Update();
        }
    }
}