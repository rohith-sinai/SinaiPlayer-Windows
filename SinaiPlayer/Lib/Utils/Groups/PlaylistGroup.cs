using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace SinaiPlayer.Lib.Utils.Groups
{
    [WinRT.GeneratedBindableCustomProperty]
    public sealed partial class PlaylistGroup : GroupInfoCollection<PlaylistViewModel>
    {
        public PlaylistGroup(object key, IEnumerable<PlaylistViewModel> items) : base(key, items) { }
    }
}
