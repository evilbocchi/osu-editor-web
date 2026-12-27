using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Extensions;
using osu.Framework.Logging;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using Realms;

namespace osu.Game.Beatmaps
{
    public partial class BeatmapManager
    {
        private RealmFileStore? folderFiles;

        /// <summary>
        /// Changes the files of a beatmap set to what others have made out of them.
        /// </summary>
        /// <remarks>
        /// Contrary to <see cref="ImportAsUpdate"/>, this doesn't lead to a new set, so everything else known about its difficulties remains.
        /// </remarks>
        /// <param name="setId">The set to change.</param>
        /// <param name="storage">Where the game keeps its data.</param>
        /// <param name="changes">The names of the changed files, and where to read them from. Those without a path have been removed.</param>
        /// <returns>The names of files which can't be read as a beatmap. These have been left as they were.</returns>
        public List<string> ApplyChanges(Guid setId, osu.Framework.Platform.Storage storage, IReadOnlyCollection<(string name, string? path)> changes)
        {
            folderFiles ??= new RealmFileStore(Realm, storage);
            var unreadable = new List<string>();

            Realm.Write(r =>
            {
                var set = r.Find<BeatmapSetInfo>(setId)!;
                var filenames = set.Beatmaps.ToDictionary(b => b.ID, b => b.Path);
                var changed = new List<(string name, BeatmapInfo info)>();

                foreach ((string name, string? path) in changes)
                {
                    if (path == null)
                    {
                        if (set.GetFile(name) is RealmNamedFileUsage file)
                            DeleteFile(set, file, r);
                        continue;
                    }

                    using (var stream = File.OpenRead(path))
                    {
                        if (isBeatmapFile(name))
                        {
                            try
                            {
                                verify(stream, set.Beatmaps.Any(b => string.Equals(filenames[b.ID], name, StringComparison.OrdinalIgnoreCase) && b.TotalObjectCount > 0));
                                var file = new RealmNamedFileUsage(folderFiles.Add(stream, r), name);
                                changed.Add((name, beatmapImporter.CreateBeatmapDifficulties(new BeatmapSetInfo { Files = { file } }, r).Single()));
                            }
                            catch (Exception e)
                            {
                                Logger.Log($"Could not read \"{name}\": {e}", LoggingTarget.Database);
                                unreadable.Add(name);
                                continue;
                            }
                        }

                        AddFile(set, stream, name, r);
                    }
                }

                // Difficulties find their file by its hash. Those which don't any more have been changed, or removed.
                var lost = set.Beatmaps.Where(b => !set.Files.Any(f => isBeatmapFile(f.Filename) && f.File.Hash == b.Hash)).ToList();
                // Files which are known by now have been renamed, or are the copy of another.
                changed.RemoveAll(c => set.Beatmaps.Any(b => b.Hash == c.info.Hash));

                update((b, name, _) => string.Equals(filenames[b.ID], name, StringComparison.OrdinalIgnoreCase));
                update((b, _, info) => b.DifficultyName == info.DifficultyName && b.Ruleset.Equals(info.Ruleset));

                foreach (var (_, info) in changed)
                {
                    if (set.Beatmaps.Any(b => b.OnlineID > 0 && b.OnlineID == info.OnlineID))
                        info.ResetOnlineInfo();
                    info.BeatmapSet = set;
                    info.Status = BeatmapOnlineStatus.LocallyModified;
                    info.LastLocalUpdate = DateTimeOffset.Now;
                    set.Beatmaps.Add(info);
                }

                foreach (var beatmap in lost)
                {
                    if (set.Beatmaps.Count == 1)
                        throw new InvalidOperationException("There has to be at least one difficulty.");
                    set.Beatmaps.Remove(beatmap);
                    r.Remove(beatmap.Metadata);
                    r.Remove(beatmap);
                }

                updateHashAndMarkDirty(set);
                ProcessBeatmap?.Invoke(set, MetadataLookupScope.None);
                workingBeatmapCache.Invalidate(set);

                void update(Func<BeatmapInfo, string, BeatmapInfo, bool> matches) => changed.RemoveAll(c =>
                {
                    var beatmap = lost.FirstOrDefault(b => matches(b, c.name, c.info));
                    if (beatmap == null)
                        return false;

                    lost.Remove(beatmap);
                    replace(beatmap, c.info, r);
                    return true;
                });
            });

            return unreadable;
        }

        private static bool isBeatmapFile(string name) => !name.Contains('/') && name.EndsWith(".osu", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Throws if something isn't a beatmap, or only a part of one, as reading it regardless would lead to an empty difficulty.
        /// </summary>
        private static void verify(Stream stream, bool hadObjects)
        {
            string text = new StreamReader(stream).ReadToEnd();
            stream.Seek(0, SeekOrigin.Begin);

            if (!text.TrimStart().StartsWith("osu file format v", StringComparison.Ordinal))
                throw new InvalidDataException("This isn't a beatmap.");
            if (hadObjects && !text.Contains("[HitObjects]", StringComparison.Ordinal))
                throw new InvalidDataException("There is no list of objects any more.");
        }

        /// <summary>Has a difficulty become what was read from its changed file.</summary>
        private static void replace(BeatmapInfo beatmap, BeatmapInfo info, Realm realm)
        {
            string previousHash = beatmap.MD5Hash;
            var previousMetadata = beatmap.Metadata;

            beatmap.Hash = info.Hash;
            beatmap.MD5Hash = info.MD5Hash;
            beatmap.DifficultyName = info.DifficultyName;
            beatmap.Ruleset = info.Ruleset;
            beatmap.OnlineID = info.OnlineID;
            beatmap.BeatDivisor = info.BeatDivisor;
            beatmap.EndTimeObjectCount = info.EndTimeObjectCount;
            beatmap.TotalObjectCount = info.TotalObjectCount;
            beatmap.Difficulty.CopyFrom(info.Difficulty);
            beatmap.Metadata = info.Metadata;
            beatmap.Status = BeatmapOnlineStatus.LocallyModified;
            beatmap.LastLocalUpdate = DateTimeOffset.Now;
            realm.Remove(previousMetadata);

            beatmap.TransferCollectionReferences(realm, previousHash);
            beatmap.UpdateLocalScores(realm);
        }
    }
}
