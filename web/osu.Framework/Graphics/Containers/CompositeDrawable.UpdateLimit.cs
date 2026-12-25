using osu.Framework.Input;
using osu.Framework.Platform.Web;
using osu.Framework.Timing;

namespace osu.Framework.Graphics.Containers
{
    public enum UpdateLimit
    {
        /// <summary>Everything happens every frame.</summary>
        None,

        /// <summary>Not every frame has an update. Still follows wherever the parent is moving to.</summary>
        Updates,

        /// <summary>Nothing about how this looks changes in between updates. Can't have anything inside which is proxied to the outside.</summary>
        Everything,
    }

    public partial class CompositeDrawable
    {
        // Has to be less than how many frames things are kept for after being disposed (IRenderer.MAX_GPU_QUEUED_FRAMES), as they may still be drawn.
        private const int max_skipped_frames = 3;

        /// <summary>The frame during which something limited has been updated last, for not all of them to end up in the same one.</summary>
        private static double lastFrameWithUpdate;

        private UpdateLimit updateLimit;
        private bool updateSkipped;
        private int skippedFrames;
        private double lastUpdate = double.NegativeInfinity;
        private DrawNode? lastDrawNode;
        private InputManager? limitInputManager;

        /// <summary>
        /// Allows for skipping updates on displays with a high refresh rate, where most of the time would otherwise be spent on what doesn't change.
        /// Doesn't apply while the mouse is inside.
        /// </summary>
        public UpdateLimit UpdateLimit
        {
            get => updateLimit;
            set
            {
                updateLimit = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private bool skipUpdate()
        {
            if (LoadState < LoadState.Loaded)
                return updateSkipped = false;

            // Time passed since the last update is taken from the clock, and has to include that of the frames in between.
            if (Clock is not LimitedClock)
                Clock = new LimitedClock(Clock);

            double elapsed = FrameTime.Current - lastUpdate;
            double interval = lastFrameWithUpdate == FrameTime.Current ? FrameTime.INTERVAL + 3 : FrameTime.INTERVAL;

            if (elapsed < interval && skippedFrames < max_skipped_frames && !isMouseInside())
            {
                skippedFrames++;
                return updateSkipped = true;
            }

            skippedFrames = 0;
            lastUpdate = lastFrameWithUpdate = FrameTime.Current;
            lastDrawNode = null;
            return updateSkipped = false;
        }

        private bool isMouseInside()
        {
            limitInputManager ??= GetContainingInputManager();
            return limitInputManager != null && ScreenSpaceDrawQuad.Contains(limitInputManager.CurrentState.Mouse.Position);
        }

        private class LimitedClock : IFrameBasedClock
        {
            private readonly IFrameBasedClock source;

            public LimitedClock(IFrameBasedClock source)
            {
                this.source = source;
                CurrentTime = source.CurrentTime;
            }

            public double CurrentTime { get; private set; }

            public double ElapsedFrameTime { get; private set; }

            public double Rate => source.Rate;

            public bool IsRunning => source.IsRunning;

            public double FramesPerSecond => source.FramesPerSecond;

            public void ProcessFrame()
            {
                double time = source.CurrentTime;
                ElapsedFrameTime = time - CurrentTime;
                CurrentTime = time;
            }
        }
    }
}
