using System;
using System.Runtime.InteropServices;
using osuTK.Graphics.ES30;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// Collects the content of all uniform buffers during a frame, for the same reason as <see cref="VertexStream"/>.
    /// </summary>
    internal static unsafe class UniformStream
    {
        /// <summary>The most any device may require.</summary>
        private const int alignment = 256;

        private static byte* data;
        private static int capacity;
        private static int length;

        /// <summary>The buffer which offsets are into.</summary>
        public static int Id { get; private set; }

        /// <summary>Changes once offsets returned previously aren't valid any more.</summary>
        public static int Generation { get; private set; } = 1;

        /// <summary>The offset of whatever is added next.</summary>
        public static int Position => length;

        /// <summary>Has everything added again before it is used, instead of referring to what came earlier.</summary>
        public static void Restart() => Generation++;

        public static void Copy(int start, ArrayStorage<byte> target) => target.Set(new ReadOnlySpan<byte>(data + start, length - start));

        /// <returns>The offset of the content.</returns>
        public static int Add(void* content, int size)
        {
            if (Id == 0)
            {
                Id = GL.GenBuffer();
                GL.Submitting += submit;
            }

            int offset = length;
            length += (size + alignment - 1) & -alignment;

            if (length > capacity)
            {
                capacity = Math.Max(length, Math.Max(capacity * 2, 1 << 16));
                data = (byte*)NativeMemory.Realloc(data, (nuint)capacity);
            }

            System.Buffer.MemoryCopy(content, data + offset, capacity - offset, size);
            return offset;
        }

        private static void submit()
        {
            if (length == 0)
                return;

            GL.Upload(BufferTarget.UniformBuffer, Id, data, length);
            length = 0;
            Generation++;
        }
    }
}
