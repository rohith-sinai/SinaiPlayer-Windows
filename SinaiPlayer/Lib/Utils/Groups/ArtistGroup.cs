using SinaiPlayer.Lib.UI.ViewModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace SinaiPlayer.Lib.Utils.Groups
{
    [WinRT.GeneratedBindableCustomProperty]
    public sealed partial class ArtistGroup : GroupInfoCollection<ArtistViewModel>
    {
        public ArtistGroup(object key, IEnumerable<ArtistViewModel> items) : base(key, items) { }
    }
}
