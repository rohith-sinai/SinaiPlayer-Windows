using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace SinaiPlayer.Lib.Utils.Groups
{
    [WinRT.GeneratedBindableCustomProperty]
    public sealed partial class AlbumGroup : GroupInfoCollection<AlbumViewModel>
    {
        public AlbumGroup(object key, IEnumerable<AlbumViewModel> items) : base(key, items) { }
    }
}
