using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SinaiPlayer.Lib.Utils
{ 
    public interface IGroupInfo
    {
        object Key { get; }
        string KeyText { get; }
    }

    public class GroupInfoCollection<T> : List<T>, IGroupInfo
    {
        public object Key { get; set; }
        public string KeyText => Key?.ToString() ?? string.Empty;

        public GroupInfoCollection() { }
        public GroupInfoCollection(object key, IEnumerable<T> items) : base(items) { Key = key; }
    }
}