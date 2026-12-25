// Waiting on these would mean waiting for another thread, of which there are none. The types here have the same names as those of .NET and
// are compiled into each of upstream's projects, where they take precedence and instead run pending work until they are signalled.

using osu.Framework.Threading;

namespace System.Threading
{
    internal class ManualResetEventSlim : IDisposable
    {
        public bool IsSet { get; private set; }

        public ManualResetEventSlim(bool initialState = false)
        {
            IsSet = initialState;
        }

        /// <summary>Only used by the desktop client's IPC server.</summary>
        public WaitHandle WaitHandle => throw new PlatformNotSupportedException();

        public void Set() => IsSet = true;
        public void Reset() => IsSet = false;

        public void Wait() => Wait(Timeout.InfiniteTimeSpan);
        public void Wait(CancellationToken cancellationToken) => Wait(Timeout.InfiniteTimeSpan, cancellationToken);
        public bool Wait(int milliseconds) => Wait(TimeSpan.FromMilliseconds(milliseconds));
        public bool Wait(int milliseconds, CancellationToken cancellationToken) => Wait(TimeSpan.FromMilliseconds(milliseconds), cancellationToken);

        public bool Wait(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            bool success = BackgroundWork.Wait(() => IsSet || cancellationToken.IsCancellationRequested, timeout == Timeout.InfiniteTimeSpan ? null : timeout);
            cancellationToken.ThrowIfCancellationRequested();

            if (!success && timeout == Timeout.InfiniteTimeSpan)
                throw new InvalidOperationException("Waited for an event which can't be set before returning to the browser.");

            return success;
        }

        public void Dispose()
        {
        }
    }

    internal class ManualResetEvent : IDisposable
    {
        private readonly ManualResetEventSlim slim;

        public ManualResetEvent(bool initialState)
        {
            slim = new ManualResetEventSlim(initialState);
        }

        public bool Set()
        {
            slim.Set();
            return true;
        }

        public bool Reset()
        {
            slim.Reset();
            return true;
        }

        public bool WaitOne()
        {
            slim.Wait();
            return true;
        }

        public bool WaitOne(int milliseconds) => slim.Wait(milliseconds);
        public bool WaitOne(TimeSpan timeout) => slim.Wait(timeout);
        public void Dispose() => slim.Dispose();
    }
}
