using SinaiPlayer.Lib.Helpers;
using SinaiPlayer.Lib.Utils;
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

namespace SinaiPlayer.Lib.Dialogs
{
    public sealed partial class TheAudioDbApiKeyDialogContent : UserControl
    {
        public string ApiKey => Key_TextBox.Text; // Read text

        public TheAudioDbApiKeyDialogContent()
        {
            this.InitializeComponent();
            Loaded += TheAudioDbApiKeyDialogContent_Loaded;
            Unloaded += TheAudioDbApiKeyDialogContent_Unloaded;

            Key_TextBox.PlaceholderText = LocalizationHelper.GetString("PasteApiKey");
        }

        private void TheAudioDbApiKeyDialogContent_Unloaded(object sender, RoutedEventArgs e)
        {
             
        }

        private void TheAudioDbApiKeyDialogContent_Loaded(object sender, RoutedEventArgs e)
        {
            Key_TextBox.Text = PreferenceUtils.GetFetchMetadataApiKey();
        }
    }
}
