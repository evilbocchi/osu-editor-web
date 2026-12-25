using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using osu.Framework.Development;

namespace osu.Framework.Threading
{
    /// <summary>
    /// Runs what would be on other threads if there were any.
    /// </summary>
    /// <remarks>
    /// .NET queues thread pool work to run between frames. As with real threads, code sometimes needs to block until such work has completed,
    /// for which it has to be run right there. <see cref="Wait"/> does so.
    /// </remarks>
    public static class BackgroundWork
    {
        private static readonly List<Func<bool>> sources = new List<Func<bool>>();

        private static readonly Func<bool> dispatch_thread_pool =
            Type.GetType("System.Threading.ThreadPoolWorkQueue, System.Private.CoreLib", true)!
                .GetMethod("Dispatch", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!
                .CreateDelegate<Func<bool>>();

        private static int nextSource;

        /// <summary>Register something with work to do. It should run one item each time it is called, and return whether there was any.</summary>
        internal static void AddSource(Func<bool> source) => sources.Add(source);

        internal static void RemoveSource(Func<bool> source) => sources.Remove(source);

        /// <summary>Run pending work for roughly the given time in milliseconds.</summary>
        public static void Run(double budget)
        {
            long start = Stopwatch.GetTimestamp();

            using (new BackgroundContext())
            {
                while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < budget)
                {
                    if (!runOne())
                        return;
                }
            }
        }

        /// <summary>Run pending work until a condition is met.</summary>
        /// <returns>Whether the condition was met. If not, either the timeout has passed or nothing remains which could still cause it.</returns>
        public static bool Wait(Func<bool> condition, TimeSpan? timeout = null)
        {
            if (condition())
                return true;

            long start = Stopwatch.GetTimestamp();

            using (new BackgroundContext())
            {
                int idle = 0;

                while (true)
                {
                    bool ran = runOne();
                    dispatch_thread_pool();

                    if (condition())
                        return true;

                    // Thread pool work doesn't report whether there was any, but may have queued more elsewhere.
                    idle = ran ? 0 : idle + 1;
                    if (idle > 64 || (timeout != null && Stopwatch.GetElapsedTime(start) > timeout))
                        return false;
                }
            }
        }

        private static bool runOne()
        {
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[nextSource++ % sources.Count]())
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Background work must not believe that it is on any of the game's threads, even if one of those is waiting for it.
        /// </summary>
        /// <remarks>
        /// The audio thread is an exception, as its operations would otherwise be queued, with the likes of <c>Track.Stop</c> then waiting
        /// for what can only happen once this returns. Upstream does the same for the update thread when it is run without other threads.
        /// </remarks>
        private readonly ref struct BackgroundContext
        {
            private readonly bool input, update, draw, audio;
            private readonly SynchronizationContext? synchronisationContext;

            public BackgroundContext()
            {
                input = ThreadSafety.IsInputThread;
                update = ThreadSafety.IsUpdateThread;
                draw = ThreadSafety.IsDrawThread;
                audio = ThreadSafety.IsAudioThread;
                synchronisationContext = SynchronizationContext.Current;

                ThreadSafety.ResetAllForCurrentThread();
                ThreadSafety.IsAudioThread = true;
                SynchronizationContext.SetSynchronizationContext(null);
            }

            public void Dispose()
            {
                ThreadSafety.IsInputThread = input;
                ThreadSafety.IsUpdateThread = update;
                ThreadSafety.IsDrawThread = draw;
                ThreadSafety.IsAudioThread = audio;
                SynchronizationContext.SetSynchronizationContext(synchronisationContext);
            }
        }
    }
}
