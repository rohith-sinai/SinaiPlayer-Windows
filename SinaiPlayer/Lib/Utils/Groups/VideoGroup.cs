using SinaiPlayer.Lib.UI.ViewModels;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace SinaiPlayer.Lib.Utils.Groups
{ 
    [WinRT.GeneratedBindableCustomProperty]
    public sealed partial class VideoGroup : GroupInfoCollection<VideoViewModel>
    {
        public VideoGroup(object key, IEnumerable<VideoViewModel> items) : base(key, items) { }
    }
}