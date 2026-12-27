using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Game.Beatmaps;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.BeatmapListing;

namespace osu.Game.Browser
{
    /// <summary>
    /// Answers requests for beatmaps using mirrors of osu!'s. Implemented by <c>src/OsuEditorWeb/wwwroot/js/mirrors.js</c>.
    /// </summary>
    internal static partial class Mirrors
    {
        private const string module = "osu-web";

        [JSImport("mirrors.search", module)]
        [return: JSMarshalAs<JSType.Promise<JSType.String>>]
        private static partial Task<string> search(string parameters);

        [JSImport("mirrors.beatmapSet", module)]
        [return: JSMarshalAs<JSType.Promise<JSType.String>>]
        private static partial Task<string> getBeatmapSet(int id, bool isBeatmap);

        [JSImport("mirrors.download", module)]
        [return: JSMarshalAs<JSType.Promise<JSType.String>>]
        private static partial Task<string> download(int request, int id, bool noVideo, [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number>>] Action<double, double> progress);

        [JSImport("mirrors.cancel", module)]
        private static partial void cancel(int request);

        private static readonly ConcurrentDictionary<string, OnlineBeatmapMetadata> known_beatmaps = new ConcurrentDictionary<string, OnlineBeatmapMetadata>();

        private static int lastRequest;

        /// <summary>Whether a filter of osu!'s own beatmap listing can be used with mirrors.</summary>
        public static bool Supports<T>(T filter) => filter is not (SearchCategory.Favourites or SearchCategory.Mine or SearchCategory.Wip);

        public static async Task<SearchBeatmapSetsResponse> Search(SearchBeatmapSetsRequest request)
        {
            string parameters = JsonConvert.SerializeObject(new
            {
                query = request.Query ?? string.Empty,
                statuses = (request.SearchCategory switch
                {
                    SearchCategory.Any => Array.Empty<string>(),
                    SearchCategory.Leaderboard => ["ranked", "approved", "qualified", "loved"],
                    SearchCategory.Ranked => ["ranked", "approved"],
                    var category => [category.ToString().ToLowerInvariant()],
                }),
                mode = request.Ruleset.OnlineID,
                genre = (int)request.Genre,
                language = (int)request.Language,
                sort = request.SortCriteria.ToString().ToLowerInvariant(),
                descending = request.SortDirection == SortDirection.Descending,
                @explicit = request.ExplicitContent == SearchExplicit.Show,
                cursor = request.Cursor,
            });

            return await parse<SearchBeatmapSetsResponse>(await search(parameters).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public static async Task<APIBeatmapSet> GetBeatmapSet(GetBeatmapSetRequest request)
        {
            var set = await parse<APIBeatmapSet>(await getBeatmapSet(request.ID, request.Type == BeatmapSetLookupType.BeatmapId).ConfigureAwait(false)).ConfigureAwait(false);

            // Same as GetBeatmapSetRequest does.
            foreach (var beatmap in set.Beatmaps)
                beatmap.BeatmapSet = set;
            return set;
        }

        /// <returns>The path of the downloaded file.</returns>
        public static async Task<string> Download(DownloadBeatmapSetRequest request, Action<float> progress)
        {
            if (request.Model is APIBeatmapSet set)
                remember(set);

            int id = ++lastRequest;
            request.Failure += _ => cancel(id);
            return await download(id, request.Model.OnlineID, request.NoVideo, (received, total) => progress((float)(received / total))).ConfigureAwait(false);
        }

        private static Task<T> parse<T>(string json) => Task.Run(() => JsonConvert.DeserializeObject<T>(json) ?? throw new JsonException("There is nothing in the response."));

        /// <summary>
        /// Takes note of what is only known online, as there's no database of it to look things up in when importing.
        /// </summary>
        private static void remember(APIBeatmapSet set)
        {
            foreach (var beatmap in set.Beatmaps.Where(b => !string.IsNullOrEmpty(b.Checksum)))
            {
                known_beatmaps[beatmap.Checksum] = new OnlineBeatmapMetadata
                {
                    BeatmapID = beatmap.OnlineID,
                    BeatmapSetID = set.OnlineID,
                    AuthorID = beatmap.AuthorID,
                    BeatmapStatus = beatmap.Status,
                    BeatmapSetStatus = set.Status,
                    DateRanked = set.Ranked,
                    DateSubmitted = set.Submitted,
                    MD5Hash = beatmap.Checksum,
                    LastUpdated = set.LastUpdated ?? beatmap.LastUpdated,
                    OnlineOffset = set.OnlineOffset,
                };
            }
        }

        /// <summary>Finds what is known about a beatmap which has been downloaded.</summary>
        public static OnlineBeatmapMetadata? Lookup(string hash) => known_beatmaps.GetValueOrDefault(hash);
    }

    /// <summary>
    /// The request of <see cref="BeatmapSetOverlay"/>. Others are made without having been asked to, and thus not answered.
    /// </summary>
    internal class ShowBeatmapSetRequest : GetBeatmapSetRequest
    {
        public ShowBeatmapSetRequest(int id, BeatmapSetLookupType type)
            : base(id, type)
        {
        }
    }
}
