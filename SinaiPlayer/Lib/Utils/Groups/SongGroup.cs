using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace SinaiPlayer.Lib.Utils.Groups
{
    [WinRT.GeneratedBindableCustomProperty]
    public sealed partial class SongGroup : GroupInfoCollection<SongViewModel>
    {
        public SongGroup(object key, IEnumerable<SongViewModel> items) : base(key, items) { }
    }
}
