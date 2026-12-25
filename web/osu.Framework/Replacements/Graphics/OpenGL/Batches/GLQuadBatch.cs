using System;
using osu.Framework.Graphics.Rendering.Vertices;

namespace osu.Framework.Graphics.OpenGL.Batches
{
    internal class GLQuadBatch<T> : GLVertexBatch<T>
        where T : unmanaged, IEquatable<T>, IVertex
    {
        public GLQuadBatch(GLRenderer renderer, int size, int maxBuffers)
            : base(renderer, size, null)
        {
        }
    }
}
