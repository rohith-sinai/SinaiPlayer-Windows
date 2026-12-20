using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services.Rest;
using SinaiPlayer.Lib.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SinaiPlayer.Lib.Services.Requests
{
    class AlbumInfoRequest
    {
        public string Title { get; }

        public string ArtistName { get; }
        public string Id { get; }

        public WikipediaResponse Info { get; private set; }

        public AlbumInfoRequest(string id, string title, string artist)
        {
            Title = title;
            ArtistName = artist;
            Id = id;
        }

        public async Task<WikipediaResponse> LoadAsync()
        {
            if (PreferenceUtils.GetIsEnabledFetchMetadata())
            {

                WikipediaResponse result = await WikipediaService.Instance.SearchForInfo(Title + " " + ArtistName + " album");

                if (result == null)
                {
                    return null;
                }


                return result;
            }
            else
            {
                return null;
            }

        }
    }
}
