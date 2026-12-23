using Windows.UI.Xaml.Controls;

namespace SinaiPlayer.Lib.UI.Adapters
{
    public sealed partial class FolderAdapter : UserControl
    {
        public FolderAdapter()
        {
            this.InitializeComponent();

            // The DataContext arrives AFTER x:Bind first evaluates (and the list also
            // recycles this control with new items), so re-run every x:Bind when it changes.
            DataContextChanged += (s, e) => Bindings.Update();
        }
    }
}
