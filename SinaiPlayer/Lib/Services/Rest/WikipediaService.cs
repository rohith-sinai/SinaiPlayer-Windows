using CommunityToolkit.WinUI.Helpers;
using Newtonsoft.Json.Linq;
using SinaiPlayer.Lib.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace SinaiPlayer.Lib.Services.Rest
{
    public sealed class WikipediaService
    {
        public static WikipediaService Instance { get; } = new WikipediaService();

        private readonly HttpClient client = new HttpClient();

        private WikipediaService()
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "SinaiPlayer/1.0 (https://rohithsinai.com; business.rohithsinai@gmail.com)"
            );
        }

        public async Task<WikipediaResponse> SearchForInfo(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null; 
             
            try
            {
                if (!NetworkHelper.Instance.ConnectionInformation.IsInternetAvailable)
                    return null;

                if (string.IsNullOrWhiteSpace(text))
                    return null;
                 

                string url =
                    "https://en.wikipedia.org/w/api.php" +
                    "?action=query" +
                    "&format=json" +
                    "&formatversion=2" +
                    "&generator=search" +
                    "&gsrsearch=" + Uri.EscapeDataString(text) +
                    "&gsrnamespace=0" +
                    "&gsrlimit=1" +
                    "&prop=extracts%7Cpageimages%7Cinfo" +
                    "&inprop=url" +
                    "&exintro=1" +
                    "&explaintext=1" +
                    "&piprop=original%7Cthumbnail" +
                    "&pithumbsize=1000" +
                    "&redirects=1";

                string json = await client.GetStringAsync(url);

                JObject obj = JObject.Parse(json);

                JArray pages = obj["query"]?["pages"] as JArray;

                JObject page = pages?.FirstOrDefault() as JObject;

                if (page == null || page["missing"] != null)
                    return null;

                string imageUrl =
                    page["original"]?["source"]?.ToString()
                    ?? page["thumbnail"]?["source"]?.ToString();

                return new WikipediaResponse
                {
                    Name = page["title"]?.ToString(),

                    Biography = page["extract"]?.ToString(),

                    ImageUrl = imageUrl,

                    WikipediaUrl = page["fullurl"]?.ToString()
                };
            }
            catch
            {
                return null;
            }
             
        } 
    }
}
