using System;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;

namespace osu.Framework.Graphics.OpenGL.Batches
{
    internal class GLLinearBatch<T> : GLVertexBatch<T>
        where T : unmanaged, IEquatable<T>, IVertex
    {
        public GLLinearBatch(GLRenderer renderer, int size, int maxBuffers, PrimitiveTopology topology)
            : base(renderer, size, topology)
        {
        }
    }
}
