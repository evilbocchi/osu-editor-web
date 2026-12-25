// Upstream fills the buffer from another thread while it is being read from. Here, files are already local and mostly in memory.

using System.IO;
using osu.Framework.Extensions;

namespace osu.Framework.IO
{
    public class AsyncBufferStream : Stream
    {
        private readonly MemoryStream buffer;

        public AsyncBufferStream(Stream stream, int blocksToReadAhead, AsyncBufferStream? shared = null)
        {
            buffer = new MemoryStream(shared != null && shared.Length == stream.Length ? shared.buffer.ToArray() : stream.ReadAllBytesToArray(), false);
            stream.Dispose();
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => buffer.Length;

        public override long Position
        {
            get => buffer.Position;
            set => buffer.Position = value;
        }

        public override int Read(byte[] destination, int offset, int count) => buffer.Read(destination, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => buffer.Seek(offset, origin);
        public override void Flush() => throw new System.NotSupportedException();
        public override void SetLength(long value) => throw new System.NotSupportedException();
        public override void Write(byte[] source, int offset, int count) => throw new System.NotSupportedException();
    }
}
