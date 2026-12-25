namespace osu.Framework.Platform.Web
{
    /// <summary>When the current frame has started, for deciding what doesn't have to be done in all of them.</summary>
    internal static class FrameTime
    {
        /// <summary>
        /// How long to wait for before doing something again which is only needed about 60 times a second, in milliseconds.
        /// Displays with up to 75 Hz don't have anything skipped, and even those with 120 Hz have only every other frame.
        /// </summary>
        public const double INTERVAL = 11;

        public static double Current { get; private set; }

        /// <summary>The time between the start of the last frame and this one.</summary>
        public static double Elapsed { get; private set; }

        public static void Advance(double time)
        {
            Elapsed = time - Current;
            Current = time;
        }
    }
}
