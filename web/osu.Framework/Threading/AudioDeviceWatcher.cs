using System;

namespace osu.Framework.Audio
{
    /// <summary>
    /// The only thread started from this namespace is one in <see cref="AudioManager"/> which looks for changes of audio devices.
    /// Browsers take care of those, so it doesn't need to run. Being the closest type of this name, this is what upstream's code resolves to.
    /// </summary>
    internal class Thread
    {
        public bool IsBackground { get; set; }

        public Thread(Action start)
        {
        }

        public void Start()
        {
        }

        public static void Sleep(int milliseconds)
        {
        }
    }
}
