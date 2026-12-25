// Replaces upstream's class of the same name, which downloads a database of all ranked beatmaps.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using osu.Framework.Platform;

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
            onlineMetadata = null;
            return false;
        }

        public Task FetchCache() => Task.CompletedTask;
        public bool IsAtLeastVersion(int version) => false;
        public DateTime? GetCacheFetchDate() => null;

        public void Dispose()
        {
        }
    }
}
