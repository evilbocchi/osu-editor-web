using System;
using System.Runtime.InteropServices;
using osu.Framework.Graphics.Rendering;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// WebGL only has uniform buffers, so this is one with several elements.
    /// </summary>
    internal unsafe class GLShaderStorageBufferObject<TData> : IShaderStorageBufferObject<TData>, IGLShaderStorageBufferObject, IStreamedUniformBuffer
        where TData : unmanaged, IEquatable<TData>
    {
        public int Size { get; }

        private readonly TData[] data;
        private int generation;
        private int offset;

        public GLShaderStorageBufferObject(GLRenderer renderer, int uboSize, int ssboSize)
        {
            data = new TData[Size = uboSize];
        }

        public TData this[int index]
        {
            get => data[index];
            set
            {
                data[index] = value;
                generation = 0;
            }
        }

        public int Id => UniformStream.Id;

        public void Bind(int index)
        {
            int size = Marshal.SizeOf(default(TData)) * Size;

            if (generation != UniformStream.Generation)
            {
                fixed (TData* pointer = data)
                    offset = UniformStream.Add(pointer, size);
                generation = UniformStream.Generation;
            }

            osuTK.Graphics.ES30.GL.BindUniformRange(index, UniformStream.Id, offset, size);
        }

        public void Flush()
        {
        }

        public void Dispose()
        {
        }
    }
}
