using System;
using System.Runtime.InteropServices;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Statistics;
using osuTK.Graphics.ES30;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// Only holds on to the data, which gets added to <see cref="UniformStream"/> when something is drawn with it.
    /// </summary>
    internal unsafe class GLUniformBuffer<TData> : IUniformBuffer<TData>, IGLUniformBuffer, IStreamedUniformBuffer
        where TData : unmanaged, IEquatable<TData>
    {
        private readonly int size = Marshal.SizeOf(default(TData));

        private TData data;
        private int generation;
        private int offset;

        public GLUniformBuffer(GLRenderer renderer)
        {
        }

        public TData Data
        {
            get => data;
            set
            {
                if (value.Equals(data))
                    return;

                data = value;
                generation = 0;
                FrameStatistics.Increment(StatisticsCounterType.UniformUpl);
            }
        }

        public int Id => UniformStream.Id;

        public void Bind(int index)
        {
            if (generation != UniformStream.Generation)
            {
                fixed (TData* pointer = &data)
                    offset = UniformStream.Add(pointer, size);
                generation = UniformStream.Generation;
            }

            GL.BindUniformRange(index, UniformStream.Id, offset, size);
        }

        public void Flush()
        {
        }

        public void Dispose()
        {
        }
    }

    internal interface IStreamedUniformBuffer
    {
        /// <summary>Makes the current data available to the shader at the given binding.</summary>
        void Bind(int index);
    }
}
