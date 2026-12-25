using System;
using osu.Framework.Graphics.Rendering.Vertices;
using osuTK.Graphics.ES30;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// Remembers everything it takes to draw something, for doing so again without going through all of it for as long as nothing has changed.
    /// </summary>
    internal class GLRecording
    {
        private static int validity;

        private readonly VertexStream vertexStream = VertexStream.Get(typeof(TexturedVertex2D), GLVertexUtils<TexturedVertex2D>.STRIDE, GLVertexUtils<TexturedVertex2D>.SetAttributes);

        /// <summary>Whether anything is being recorded. There can't be recordings within others.</summary>
        public static bool IsRecording { get; private set; }

        /// <summary>
        /// How often something is repeated at most. Everything that changes is supposed to be noticed, but in case it isn't there would
        /// otherwise be no end to it.
        /// </summary>
        private const int max_repeats = 16;

        /// <summary>Drawing fewer vertices than this isn't slow enough to do anything about it.</summary>
        private const int min_vertices = 4 * 24;

        private bool isRecording;
        private int version, repeats, tooSmallVersion;
        private int submissions, taken, totalTaken;
        private int commandStart, vertexStart, uniformStart;

        private bool isAvailable;
        private int[]? startState, endState;
        private readonly ArrayStorage<int> commands = new ArrayStorage<int>();
        private readonly ArrayStorage<byte> vertices = new ArrayStorage<byte>();
        private readonly ArrayStorage<byte> uniforms = new ArrayStorage<byte>();
        private int recordedValidity = -1;

        /// <summary>To be called when something ceases to exist which may be referred to.</summary>
        public static void InvalidateAll() => validity++;

        /// <summary>Whether recording this version turned out to not be worth it.</summary>
        public bool IsTooSmall(int version) => tooSmallVersion == version;

        /// <summary>Starts recording. There can't be any vertices left to be drawn.</summary>
        /// <param name="version">Identifies what is about to be drawn.</param>
        public void Begin(int version)
        {
            this.version = version;
            repeats = 0;
            isAvailable = false;
            GL.Prepare();

            commandStart = GL.Position;
            isRecording = GL.RecordState();
            if (!isRecording)
                return;

            IsRecording = true;
            submissions = GL.Submissions;
            GL.CopyState(ref startState);
            UniformStream.Restart();
            uniformStart = UniformStream.Position;
            vertexStart = vertexStream.Align();
            taken = vertexStream.Taken;
            totalTaken = VertexStream.TotalTaken;
            recordedValidity = validity;
        }

        /// <summary>Stops recording. There can't be any vertices left to be drawn.</summary>
        public void End()
        {
            if (!isRecording)
                return;

            isRecording = IsRecording = false;

            int count = vertexStream.Align() - vertexStart;

            // Anything out of the ordinary, such as other types of vertices or textures being uploaded in the middle, is left to be drawn normally.
            if (GL.Submissions != submissions || recordedValidity != validity
                                              || VertexStream.TotalTaken - totalTaken != vertexStream.Taken - taken
                                              || vertexStart % VertexStream.PAGE_SIZE + count > VertexStream.PAGE_SIZE)
                return;

            if (count < min_vertices)
            {
                tooSmallVersion = version;
                return;
            }

            if (!GL.TryCopyCommands(commandStart, commands))
                return;

            GL.CopyState(ref endState);
            vertexStream.Copy(vertexStart, count, vertices);
            UniformStream.Copy(uniformStart, uniforms);
            isAvailable = true;
        }

        /// <summary>Draws what was recorded. There can't be any vertices left to be drawn.</summary>
        /// <returns>Whether that was possible.</returns>
        /// <param name="version">Identifies what is supposed to be drawn.</param>
        public unsafe bool TryRepeat(int version)
        {
            if (!isAvailable || recordedValidity != validity || this.version != version || repeats >= max_repeats)
                return false;

            if (!GL.HasRoom(commands.Length))
                GL.Submit();

            if (!GL.HasRoom(commands.Length) || !GL.CanRepeat(startState!) || !vertexStream.FitsPage(vertices.Length / GLVertexUtils<TexturedVertex2D>.STRIDE))
                return false;

            var (start, vertexArray) = vertexStream.Repeat(vertices.Content);

            int uniformOffset = 0;

            if (uniforms.Length > 0)
            {
                fixed (byte* pointer = uniforms.Content)
                    uniformOffset = UniformStream.Add(pointer, uniforms.Length) - uniformStart;
            }

            int indexOffset = (start % VertexStream.PAGE_SIZE - vertexStart % VertexStream.PAGE_SIZE) / 4 * 6 * sizeof(ushort);
            GL.Repeat(commands.Content, endState!, vertexArray, indexOffset, uniformOffset);
            repeats++;
            return true;
        }
    }

    /// <summary>An array which is only replaced when it's too small, as there's quite some work for the garbage collector otherwise.</summary>
    internal class ArrayStorage<T>
        where T : unmanaged
    {
        private T[] array = [];

        public int Length { get; private set; }

        public ReadOnlySpan<T> Content => array.AsSpan(0, Length);

        public void Set(ReadOnlySpan<T> content)
        {
            if (content.Length > array.Length)
                array = new T[content.Length + content.Length / 4];

            content.CopyTo(array);
            Length = content.Length;
        }
    }
}
