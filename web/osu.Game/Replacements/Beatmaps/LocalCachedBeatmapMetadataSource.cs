// Replaces upstream's class of the same name, which downloads a database of all ranked beatmaps. Only knows those downloaded in-game.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using osu.Framework.Platform;
using osu.Game.Browser;

namespace osu.Game.Beatmaps
{
    public class LocalCachedBeatmapMetadataSource : IOnlineBeatmapMetadataSource
    {
        public LocalCachedBeatmapMetadataSource(Storage storage)
        {
        }

        public bool Available => false;

        public bool TryLookup(BeatmapInfo beatmapInfo, [NotNullWhen(true)] out OnlineBeatmapMetadata? onlineMetadata)
        {
            onlineMetadata = Mirrors.Lookup(beatmapInfo.MD5Hash);
            return onlineMetadata != null;
        }

        public Task FetchCache() => Task.CompletedTask;
        public bool IsAtLeastVersion(int version) => false;
        public DateTime? GetCacheFetchDate() => null;

        public void Dispose()
        {
        }
    }
}
