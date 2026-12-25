using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osuTK.Graphics.ES30;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// Collects the vertices of everything drawn during a frame, for all of them to be uploaded at once.
    /// </summary>
    /// <remarks>
    /// Upstream has a buffer for each draw call instead, and only uploads what differs from the last frame. Comparing, uploading and switching
    /// between hundreds of buffers takes longer than starting over though, as every call has to go through the browser.
    /// </remarks>
    internal sealed unsafe class VertexStream
    {
        /// <summary>How many vertices can be reached by indices, which are 16 bits.</summary>
        public const int PAGE_SIZE = 1 << 16;

        private const int indices_per_page = PAGE_SIZE / 4 * 6;

        private static readonly Dictionary<Type, VertexStream> streams = new Dictionary<Type, VertexStream>();
        private static int quadIndices;

        private readonly int stride;
        private readonly Action setAttributes;
        private readonly int buffer;

        // One for each page, as there's no way to offset indices other than by where the vertices begin.
        private readonly List<int> vertexArrays = new List<int>();

        private byte* data;
        private int capacity = 4096;
        private int count;

        /// <summary>How many of the vertices belong to calls recorded already.</summary>
        private int drawn;

        private VertexStream(int stride, Action setAttributes)
        {
            this.stride = stride;
            this.setAttributes = setAttributes;

            data = (byte*)NativeMemory.Alloc((nuint)capacity, (nuint)stride);
            buffer = GL.GenBuffer();
            GL.Submitting += submit;
        }

        public static VertexStream Get(Type type, int stride, Action setAttributes)
        {
            if (!streams.TryGetValue(type, out var stream))
                streams[type] = stream = new VertexStream(stride, setAttributes);
            return stream;
        }

        /// <summary>The number of vertices waiting to be drawn.</summary>
        public int Pending => count - drawn;

        /// <summary>Adds vertices, which have to be written to where this returns before anything else is done.</summary>
        public void* Append(int vertices)
        {
            if (count + vertices > capacity)
            {
                capacity = Math.Max(capacity * 2, count + vertices);
                data = (byte*)NativeMemory.Realloc(data, (nuint)capacity * (nuint)stride);
            }

            byte* pointer = data + (nint)count * stride;
            count += vertices;
            return pointer;
        }

        /// <summary>Has to be called before the first vertex of a quad when there are none pending, and whenever <see cref="IsPageFull"/>.</summary>
        public void BeginQuads()
        {
            count = (count + 3) & ~3;
            drawn = count;
        }

        /// <summary>Whether the next vertex can't be part of the same call as those pending, if they are quads.</summary>
        public bool IsPageFull => count % PAGE_SIZE == 0;

        /// <summary>How often anything was taken from any stream.</summary>
        public static int TotalTaken { get; private set; }

        /// <summary>How often anything was taken from this stream.</summary>
        public int Taken { get; private set; }

        /// <summary>Aligns the next vertex to that of a quad.</summary>
        /// <returns>The index of that vertex. None may be pending.</returns>
        public int Align()
        {
            BeginQuads();
            return count;
        }

        /// <summary>Copies vertices which have been taken already.</summary>
        public void Copy(int start, int vertices, ArrayStorage<byte> target) => target.Set(new ReadOnlySpan<byte>(data + (nint)start * stride, vertices * stride));

        /// <summary>Whether this many vertices can be reached by the indices of a single page.</summary>
        public bool FitsPage(int vertices) => ((count + 3) & ~3) % PAGE_SIZE + vertices <= PAGE_SIZE;

        /// <summary>Adds vertices from <see cref="Copy"/> as if they had been taken. None may be pending.</summary>
        /// <returns>The index of the first one, and the vertex array to draw them with.</returns>
        public (int start, int vertexArray) Repeat(ReadOnlySpan<byte> vertices)
        {
            int start = Align();
            void* pointer = Append(vertices.Length / stride);
            vertices.CopyTo(new Span<byte>(pointer, vertices.Length));
            drawn = count;

            int page = start / PAGE_SIZE;
            while (vertexArrays.Count <= page)
                createVertexArray();
            return (start, vertexArrays[page]);
        }

        /// <summary>Takes the pending vertices, for them to be drawn by whichever call is recorded next.</summary>
        /// <returns>The first vertex, or the first index for <paramref name="quads"/>.</returns>
        public int Take(bool quads)
        {
            int start = drawn;
            drawn = count;
            Taken++;
            TotalTaken++;

            int page = quads ? start / PAGE_SIZE : 0;
            while (vertexArrays.Count <= page)
                createVertexArray();

            GL.BindVertexArray(vertexArrays[page]);
            return quads ? start % PAGE_SIZE / 4 * 6 : start;
        }

        private void createVertexArray()
        {
            int page = vertexArrays.Count;
            int array = GL.GenVertexArray();
            vertexArrays.Add(array);

            GL.BindVertexArray(array);
            GL.BindBuffer(BufferTarget.ArrayBuffer, buffer);
            VertexOffset = page * PAGE_SIZE * stride;
            setAttributes();
            VertexOffset = 0;
            GL.BindBuffer(BufferTarget.ElementArrayBuffer, quadIndices);
        }

        /// <summary>To be added to the offset of all attributes while they are being set.</summary>
        public static int VertexOffset { get; private set; }

        /// <summary>Uploads what is needed for drawing quads, unless it already was. Can't be done while in the middle of recording a call.</summary>
        public static void PrepareQuadIndices()
        {
            if (quadIndices != 0)
                return;

            ushort[] indices = new ushort[indices_per_page];

            for (int i = 0, j = 0; j < indices.Length; i += 4, j += 6)
            {
                indices[j] = (ushort)i;
                indices[j + 1] = (ushort)(i + 1);
                indices[j + 2] = (ushort)(i + 3);
                indices[j + 3] = (ushort)(i + 2);
                indices[j + 4] = (ushort)(i + 3);
                indices[j + 5] = (ushort)(i + 1);
            }

            quadIndices = GL.GenBuffer();
            // Which indices are bound is part of the vertex array.
            GL.BindVertexArray(0);
            GL.BindBuffer(BufferTarget.ElementArrayBuffer, quadIndices);
            GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(ushort), indices, BufferUsageHint.StaticDraw);
        }

        private void submit()
        {
            if (drawn > 0)
                GL.Upload(BufferTarget.ArrayBuffer, buffer, data, drawn * stride);

            // Something might have to be executed right in the middle of a batch.
            int pending = Pending;
            if (pending > 0 && drawn > 0)
                System.Buffer.MemoryCopy(data + (nint)drawn * stride, data, (long)capacity * stride, (long)pending * stride);

            drawn = 0;
            count = pending;
        }
    }
}
