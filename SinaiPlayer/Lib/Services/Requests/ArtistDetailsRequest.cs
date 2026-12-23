using SinaiPlayer.Lib.Models;
using SinaiPlayer.Lib.Services.Rest;
using SinaiPlayer.Lib.Utils;
using System.Threading.Tasks;

namespace SinaiPlayer.Lib.Services.Requests
{
    /// <summary>
    /// Replaces ArtistInfoRequest (and the old slideshow call). One request returns the whole
    /// TheAudioDB artist: bio, genre/style/mood, years, country, links, every raw field, and the
    /// slideshow images (<see cref="AudioDbArtist.Artworks"/>).
    /// Caching (memory + disk) and de-duplication happen inside TheAudioDbService.
    /// </summary>
    class ArtistDetailsRequest
    {
        public string Name { get; }
        public string Id { get; }

        public AudioDbArtist Details { get; private set; }

        public ArtistDetailsRequest(string id, string name)
        {
            Name = name;
            Id = id;
        }

        /// <param name="includeImages">
        /// False = bio and fields only (no image loading/downloading), for screens that don't
        /// show the slideshow.
        /// </param>
        public async Task<AudioDbArtist> LoadAsync(bool includeImages = true)
        {
            if (!PreferenceUtils.GetIsEnabledFetchMetadata() || PreferenceUtils.GetFetchMetadataApiKey() == null || PreferenceUtils.GetFetchMetadataApiKey() == "")
                return null;

            Details = await TheAudioDbService.Instance.GetArtistAsync(Id, Name, includeImages);

            return Details;
        }
    }
}