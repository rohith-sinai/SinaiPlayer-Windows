using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace SinaiPlayer.Lib.Models
{
    // =====================================================================
    // Shared helpers
    // =====================================================================
    internal static class AudioDbJson
    {
        // Flattens one TheAudioDB object into field -> string (null for empty / null values).
        // Nothing keeps a reference to the JsonDocument, so it can be disposed right after.
        public static Dictionary<string, string> ReadFields(JsonElement element)
        {
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (element.ValueKind != JsonValueKind.Object)
                return fields;

            foreach (var p in element.EnumerateObject())
            {
                string value = null;

                switch (p.Value.ValueKind)
                {
                    case JsonValueKind.String:
                        value = p.Value.GetString();
                        break;
                    case JsonValueKind.Number:
                    case JsonValueKind.True:
                    case JsonValueKind.False:
                        value = p.Value.GetRawText();
                        break;
                }

                fields[p.Name] = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }

            return fields;
        }

        public static string Get(IReadOnlyDictionary<string, string> fields, string key)
            => fields.TryGetValue(key, out var value) ? value : null;

        public static int? GetInt(IReadOnlyDictionary<string, string> fields, string key)
            => int.TryParse(Get(fields, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
                ? n
                : (int?)null;

        // TheAudioDB stores translations as strBiographyEN / DE / FR / CN / JP ... and
        // strDescriptionEN / DE ... The suffixes are NOT always ISO codes.
        public static string Localized(IReadOnlyDictionary<string, string> fields, string prefix, string languageCode)
        {
            string suffix = ToSuffix(languageCode ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

            if (suffix != null && fields.TryGetValue(prefix + suffix, out var value) && value != null)
                return value;

            if (fields.TryGetValue(prefix + "EN", out value) && value != null)
                return value;

            // Last resort: any translation that exists.
            return fields
                .Where(kv => kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                .Select(kv => kv.Value)
                .FirstOrDefault();
        }

        private static string ToSuffix(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;

            code = code.Trim().ToLowerInvariant();

            if (code.Length > 2)
                code = code.Substring(0, 2);

            switch (code)
            {
                case "ja": return "JP";
                case "zh": return "CN";
                case "sv": return "SE";
                case "he": return "IL";
                case "nb":
                case "nn": return "NO";
                default: return code.ToUpperInvariant();
            }
        }
    }

    // =====================================================================
    // ARTIST
    // =====================================================================

    /// <summary>
    /// Everything TheAudioDB knows about an artist. Text fields are always available; the image
    /// properties (Thumb, Logo, Artworks ...) are filled by TheAudioDbService depending on the
    /// <c>AudioDbImages</c> flags the caller asked for.
    /// </summary>
    public sealed class AudioDbArtist
    {
        private Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static AudioDbArtist FromJson(JsonElement element)
            => new AudioDbArtist { fields = AudioDbJson.ReadFields(element) };

        /// <summary>Any raw TheAudioDB field, e.g. artist["strLastFMChart"]. Null when missing.</summary>
        public string this[string key] => AudioDbJson.Get(fields, key);

        public IReadOnlyDictionary<string, string> Fields => fields;

        // ---- Text ----
        public string Id => this["idArtist"];
        public string Name => this["strArtist"];
        public string AlternateName => this["strArtistAlternate"];
        public string Genre => this["strGenre"];
        public string Style => this["strStyle"];
        public string Mood => this["strMood"];
        public string Country => this["strCountry"];
        public string CountryCode => this["strCountryCode"];
        public string Label => this["strLabel"];
        public string Gender => this["strGender"];
        public string Website => this["strWebsite"];
        public string Facebook => this["strFacebook"];
        public string Twitter => this["strTwitter"];
        public string MusicBrainzId => this["strMusicBrainzID"];
        public string Disbanded => this["strDisbanded"];
        public int? FormedYear => AudioDbJson.GetInt(fields, "intFormedYear");
        public int? BornYear => AudioDbJson.GetInt(fields, "intBornYear");
        public int? DiedYear => AudioDbJson.GetInt(fields, "intDiedYear");
        public int? Members => AudioDbJson.GetInt(fields, "intMembers");

        /// <summary>Biography in the given language code ("en", "de", "ja" ...). Defaults to the UI language, falls back to English.</summary>
        public string GetBiography(string languageCode = null)
            => AudioDbJson.Localized(fields, "strBiography", languageCode);

        // ---- Image URLs (what the API returned) ----
        public string ThumbUrl => this["strArtistThumb"];
        public string WideThumbUrl => this["strArtistWideThumb"];
        public string LogoUrl => this["strArtistLogo"];
        public string BannerUrl => this["strArtistBanner"];
        public string CutoutUrl => this["strArtistCutout"];
        public string ClearartUrl => this["strArtistClearart"];
        public string Fanart1Url => this["strArtistFanart"];
        public string Fanart2Url => this["strArtistFanart2"];
        public string Fanart3Url => this["strArtistFanart3"];
        public string Fanart4Url => this["strArtistFanart4"];

        // Fixed slots, so slot N is always the same picture in the disk cache (Images/N.jpg):
        // 0-3 = fanart 1-4, 4 = wide thumb. Missing pictures leave a null gap.
        internal string[] SlideshowSlotUrls => new[]
        {
            Fanart1Url, Fanart2Url, Fanart3Url, Fanart4Url, WideThumbUrl
        };

        public IEnumerable<string> SlideshowImageUrls => SlideshowSlotUrls.Where(u => !string.IsNullOrWhiteSpace(u));

        // ---- Downloaded + cached images (filled by the service) ----
        public MediaArtwork Thumb { get; internal set; }
        public MediaArtwork WideThumb { get; internal set; }
        public MediaArtwork Logo { get; internal set; }
        public MediaArtwork Banner { get; internal set; }
        public MediaArtwork Cutout { get; internal set; }
        public MediaArtwork Clearart { get; internal set; }

        /// <summary>Fanart 1-4 only.</summary>
        public List<MediaArtwork> Fanarts { get; internal set; } = new List<MediaArtwork>();

        /// <summary>Slideshow images (fanart 1-4 + wide thumb). Your own copy - safe to shuffle.</summary>
        public List<MediaArtwork> Artworks { get; internal set; } = new List<MediaArtwork>();

        // The service hands every caller its own copy, so image results never leak between callers.
        internal AudioDbArtist Copy()
        {
            var copy = (AudioDbArtist)MemberwiseClone();
            copy.Fanarts = new List<MediaArtwork>();
            copy.Artworks = new List<MediaArtwork>();
            return copy;
        }
    }

    // =====================================================================
    // ALBUM
    // =====================================================================

    public sealed class AudioDbAlbum
    {
        private Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static AudioDbAlbum FromJson(JsonElement element)
            => new AudioDbAlbum { fields = AudioDbJson.ReadFields(element) };

        public string this[string key] => AudioDbJson.Get(fields, key);

        public IReadOnlyDictionary<string, string> Fields => fields;

        // ---- Text ----
        public string Id => this["idAlbum"];
        public string ArtistId => this["idArtist"];
        public string Name => this["strAlbum"];
        public string ArtistName => this["strArtist"];
        public string Genre => this["strGenre"];
        public string Style => this["strStyle"];
        public string Mood => this["strMood"];
        public string Theme => this["strTheme"];
        public string Speed => this["strSpeed"];
        public string Location => this["strLocation"];
        public string Label => this["strLabel"];
        public string ReleaseFormat => this["strReleaseFormat"];
        public string Review => this["strReview"];
        public string MusicBrainzId => this["strMusicBrainzID"];
        public string MusicBrainzArtistId => this["strMusicBrainzArtistID"];
        public int? Year => AudioDbJson.GetInt(fields, "intYearReleased");
        public int? Sales => AudioDbJson.GetInt(fields, "intSales");
        public int? ScoreVotes => AudioDbJson.GetInt(fields, "intScoreVotes");

        public double? Score =>
            double.TryParse(this["intScore"], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : (double?)null;

        /// <summary>Album description in the given language code. Defaults to the UI language, falls back to English.</summary>
        public string GetDescription(string languageCode = null)
            => AudioDbJson.Localized(fields, "strDescription", languageCode);

        // ---- Image URLs ----
        public string ThumbUrl => this["strAlbumThumbHQ"] ?? this["strAlbumThumb"];
        public string BackUrl => this["strAlbumThumbBack"];
        public string CdArtUrl => this["strAlbumCDart"];
        public string SpineUrl => this["strAlbumSpine"];
        public string Case3DUrl => this["strAlbum3DCase"];
        public string Flat3DUrl => this["strAlbum3DFlat"];
        public string Face3DUrl => this["strAlbum3DFace"];
        public string Thumb3DUrl => this["strAlbum3DThumb"];

        // ---- Downloaded + cached images (filled by the service) ----
        public MediaArtwork Thumb { get; internal set; }
        public MediaArtwork Back { get; internal set; }
        public MediaArtwork CdArt { get; internal set; }
        public MediaArtwork Spine { get; internal set; }
        public MediaArtwork Case3D { get; internal set; }
        public MediaArtwork Flat3D { get; internal set; }
        public MediaArtwork Face3D { get; internal set; }
        public MediaArtwork Thumb3D { get; internal set; }

        internal AudioDbAlbum Copy() => (AudioDbAlbum)MemberwiseClone();
    }
}