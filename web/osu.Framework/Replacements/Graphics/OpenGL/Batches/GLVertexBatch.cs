using System;
using System.Runtime.CompilerServices;
using osu.Framework.Graphics.OpenGL.Buffers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;

namespace osu.Framework.Graphics.OpenGL.Batches
{
    /// <summary>
    /// What a batch does regardless of its type of vertex. Not being generic keeps this fast, as the compiler shares code between generic types.
    /// </summary>
    internal abstract class GLVertexBatch : IVertexBatch
    {
        /// <summary>The most vertices drawn at once.</summary>
        public int Size { get; }

        private readonly GLRenderer renderer;
        private readonly VertexStream stream;
        private readonly PrimitiveTopology topology;
        private readonly bool quads;

        /// <summary>The delegate which adds a single vertex. Whoever is given it may use <see cref="Append"/> instead.</summary>
        public Delegate AddDelegate { get; protected init; } = null!;

        protected GLVertexBatch(GLRenderer renderer, VertexStream stream, int size, PrimitiveTopology? topology)
        {
            this.renderer = renderer;
            this.stream = stream;
            this.topology = topology ?? PrimitiveTopology.Triangles;
            quads = topology == null;

            // There are no buffers which would have to be large enough, so all quads which can be drawn at once are.
            Size = quads ? VertexStream.PAGE_SIZE : size;

            if (quads)
                VertexStream.PrepareQuadIndices();
        }

        /// <summary>Adds vertices, which have to be written to where this returns before anything else is done.</summary>
        /// <param name="vertices">How many to add. Has to be 1 or 4 for quads.</param>
        public unsafe void* Append(int vertices)
        {
            renderer.SetActiveBatch(this);

            if (quads)
            {
                if (stream.Pending == 0)
                    stream.BeginQuads();
                else if (stream.IsPageFull)
                {
                    Draw();
                    stream.BeginQuads();
                }
            }
            else if (stream.Pending >= Size)
                Draw();

            return stream.Append(vertices);
        }

        public int Draw()
        {
            int count = stream.Pending;
            if (count == 0)
                return 0;

            osuTK.Graphics.ES30.GL.Prepare();
            renderer.DrawStream(topology, stream.Take(quads), quads ? count / 4 * 6 : count, quads);
            return count;
        }

        void IVertexBatch.ResetCounters()
        {
        }

        public void Dispose()
        {
        }
    }

    internal abstract class GLVertexBatch<T> : GLVertexBatch, IVertexBatch<T>
        where T : unmanaged, IEquatable<T>, IVertex
    {
        public Action<T> AddAction { get; }

        protected GLVertexBatch(GLRenderer renderer, int size, PrimitiveTopology? topology)
            : base(renderer, VertexStream.Get(typeof(T), GLVertexUtils<T>.STRIDE, GLVertexUtils<T>.SetAttributes), size, topology)
        {
            AddDelegate = AddAction = Add;
        }

        public unsafe void Add(T vertex) => Unsafe.WriteUnaligned(Append(1), vertex);
    }
}
