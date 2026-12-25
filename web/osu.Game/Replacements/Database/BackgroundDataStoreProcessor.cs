// Replaces upstream's class of the same name, which goes through everything without a break. This would freeze the game as there's only
// a single thread, so here each beatmap is processed on its own, in between frames. Upstream also repairs data left behind by its older
// versions and updates scores for submission, neither of which is applicable.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Screens.Play;

namespace osu.Game.Database
{
    /// <summary>
    /// Updates star ratings after an update has changed how they're calculated.
    /// </summary>
    public partial class BackgroundDataStoreProcessor : Component
    {
        /// <summary>Below this amount, processing is quick enough to not be worth mentioning.</summary>
        private const int notification_threshold = 10;

        [Resolved]
        private RulesetStore rulesetStore { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private RealmAccess realmAccess { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> gameBeatmap { get; set; } = null!;

        [Resolved]
        private ILocalUserPlayInfo? localUserPlayInfo { get; set; }

        [Resolved]
        private INotificationOverlay? notificationOverlay { get; set; }

        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

        protected override void LoadComplete()
        {
            base.LoadComplete();

            clearOutdatedStarRatings();

            var ids = realmAccess.Run(r => r.All<BeatmapInfo>().Where(b => b.StarRating < 0 && b.BeatmapSet != null).AsEnumerable().Select(b => b.ID).ToArray());

            if (ids.Length > 0)
                _ = process(ids, cancellation.Token);
        }

        private void clearOutdatedStarRatings()
        {
            foreach (var ruleset in rulesetStore.AvailableRulesets)
            {
                // The beatmap provided doesn't matter for this.
                int currentVersion = ruleset.CreateInstance().CreateDifficultyCalculator(gameBeatmap.Value).Version;

                if (ruleset.LastAppliedDifficultyVersion >= currentVersion)
                    continue;

                realmAccess.Write(r =>
                {
                    foreach (var beatmap in r.All<BeatmapInfo>())
                    {
                        if (beatmap.Ruleset.ShortName == ruleset.ShortName)
                            beatmap.StarRating = -1;
                    }

                    r.Find<RulesetInfo>(ruleset.ShortName)!.LastAppliedDifficultyVersion = currentVersion;
                });
            }
        }

        private async Task process(IReadOnlyList<Guid> ids, CancellationToken token)
        {
            Logger.Log($"Updating star ratings of {ids.Count} beatmaps.");

            ProgressNotification? notification = null;

            if (ids.Count >= notification_threshold && notificationOverlay != null)
            {
                notificationOverlay.Post(notification = new ProgressNotification
                {
                    Text = "Updating star ratings",
                    CompletionText = "Star ratings have been updated",
                    State = ProgressNotificationState.Active,
                });
            }

            for (int i = 0; i < ids.Count; i++)
            {
                // What remains is picked up again on the next start.
                if (token.IsCancellationRequested || notification?.State == ProgressNotificationState.Cancelled)
                    return;

                await Task.Delay(localUserPlayInfo?.PlayingState.Value is null or LocalUserPlayingState.NotPlaying ? 20 : 2000, CancellationToken.None).ConfigureAwait(false);

                if (localUserPlayInfo?.PlayingState.Value is not (null or LocalUserPlayingState.NotPlaying))
                {
                    i--;
                    continue;
                }

                processBeatmap(ids[i]);

                if (notification != null)
                    notification.Progress = (float)(i + 1) / ids.Count;
            }

            if (notification != null)
                notification.State = ProgressNotificationState.Completed;
        }

        private void processBeatmap(Guid id)
        {
            if (realmAccess.Run(r => r.Find<BeatmapInfo>(id)?.Detach()) is not BeatmapInfo beatmap)
                return;

            try
            {
                var working = beatmapManager.GetWorkingBeatmap(beatmap);
                double starRating = beatmap.Ruleset.CreateInstance().CreateDifficultyCalculator(working).Calculate().StarRating;

                realmAccess.Write(r =>
                {
                    if (r.Find<BeatmapInfo>(id) is BeatmapInfo live)
                        live.StarRating = starRating;
                });

                ((IWorkingBeatmapCache)beatmapManager).Invalidate(beatmap);
            }
            catch (Exception e)
            {
                Logger.Log($"Updating the star rating of {beatmap} failed: {e}");
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            cancellation.Cancel();
            base.Dispose(isDisposing);
        }
    }
}
