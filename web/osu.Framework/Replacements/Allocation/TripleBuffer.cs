using System;

namespace osu.Framework.Allocation
{
    /// <summary>
    /// Upstream has one of these being written while another one is being read. With a single thread there's never both at the same time, so one is
    /// enough. More would only mean that whatever changes has to be copied to each of them.
    /// </summary>
    internal class TripleBuffer<T>
        where T : class
    {
        public const int DEFAULT_READ_TIMEOUT = 100;

        private readonly Buffer buffer = new Buffer();

        public Buffer GetForWrite()
        {
            buffer.LastUsage = UsageType.Write;
            return buffer;
        }

        /// <returns>The buffer, or <c>null</c> if it hasn't been written since it was last read.</returns>
        public Buffer? GetForRead(int timeout = DEFAULT_READ_TIMEOUT)
        {
            if (buffer.LastUsage != UsageType.Write || buffer.Object == null)
                return null;

            buffer.LastUsage = UsageType.Read;
            return buffer;
        }

        public class Buffer : IDisposable
        {
            public T? Object;

            public UsageType LastUsage;

            public readonly int Index;

            public void Dispose()
            {
            }
        }

        public enum UsageType
        {
            Read,
            Write
        }
    }
}
