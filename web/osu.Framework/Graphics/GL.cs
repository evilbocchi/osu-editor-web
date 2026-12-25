// The renderer upstream is written against osuTK's OpenGL ES bindings, which look up every entry point by name at runtime and
// call through function pointers. Neither is possible in WebAssembly, where calls need to be known when linking. The classes below
// have the same full names as osuTK's, and being part of this compilation they take precedence over the ones in the package.
//
// If an upstream update uses a function which isn't here, compilation will fail naming it. Add it to the appropriate section.

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using osu.Framework.Graphics.OpenGL.Buffers;
using ES = osuTK.Graphics.ES30;

namespace osuTK.Graphics.ES30
{
    internal unsafe class GL : BindingsStub
    {
        private const string lib = "gl";

        #region Recording

        // Calls made while drawing are only written down, to be replayed by native/gl.c in one go. Everything else first has to submit what has
        // been recorded up to then, so that it is executed in order (except for creating names, which nothing can depend on yet).

        /// <summary>Matches <c>glweb_execute</c> in native/gl.c.</summary>
        private enum Command
        {
            DrawElements = 1,
            DrawArrays,
            BindBufferRange,
            Scissor,
            ActiveTexture,
            BindTexture,
            BindVertexArray,
            UseProgram,
            BlendEquationSeparate,
            BlendFuncSeparate,
            Enable,
            Disable,
            BindFramebuffer,
            Viewport,
            Clear,
            ClearColor,
            ClearDepth,
            ClearStencil,
            ColorMask,
            DepthMask,
            DepthFunc,
            StencilFunc,
            StencilOp,
            Uniform1,
            TexParameter,
            BindRenderbuffer,
            RenderbufferStorage,
            InvalidateFramebuffer,
            BindBuffer,
            BindBufferBase,
            EnableVertexAttribArray,
            VertexAttribPointer,
            VertexAttribIPointer,
            UniformBlockBinding,
        }

        private const int capacity = 1 << 16;
        private const int longest_command = 8;

        /// <summary>How long commands are, including themselves.</summary>
        private static ReadOnlySpan<byte> lengths => [0, 5, 4, 6, 5, 2, 3, 2, 2, 3, 5, 2, 2, 3, 5, 2, 5, 2, 2, 5, 2, 2, 4, 4, 3, 4, 3, 5, 3, 3, 4, 2, 7, 6, 4];

        /// <summary>Changes whenever commands are executed.</summary>
        public static int Submissions { get; private set; }

        private static readonly int* commands = (int*)NativeMemory.Alloc(capacity, sizeof(int));
        private static int length;

        [DllImport(lib)]
        private static extern void glweb_execute(int* commands, int count);

        /// <summary>Invoked before recorded commands are executed, to upload the data they use.</summary>
        public static event Action? Submitting;

        /// <summary>Executes everything recorded so far.</summary>
        public static void Submit()
        {
            if (length == 0)
                return;

            int count = length;
            length = 0;
            Submissions++;

            Submitting?.Invoke();
            glweb_execute(commands, count);
        }

        /// <summary>Makes sure that nothing gets submitted during the next few calls.</summary>
        public static void Prepare()
        {
            if (length > capacity - 256)
                Submit();
        }

        [DllImport(lib)]
        private static extern void glBindBuffer(BufferTarget target, int buffer);

        /// <summary>Replaces the content of a buffer right away, for <see cref="Submitting"/>.</summary>
        public static void Upload(BufferTarget target, int buffer, void* data, int size)
        {
            glBindBuffer(target, buffer);
            glBufferData(target, size, data, BufferUsageHint.DynamicDraw);
        }

        private static int* record(Command command, int arguments)
        {
            if (length > capacity - longest_command)
                Submit();

            int* pointer = commands + length;
            length += arguments + 1;
            *pointer = (int)command;
            return pointer;
        }

        private static void record(Command command, int a, int b)
        {
            int* c = record(command, 2);
            c[1] = a;
            c[2] = b;
        }

        private static void record(Command command, int a, int b, int d)
        {
            int* c = record(command, 3);
            c[1] = a;
            c[2] = b;
            c[3] = d;
        }

        private static void record(Command command, int a, int b, int d, int e)
        {
            int* c = record(command, 4);
            c[1] = a;
            c[2] = b;
            c[3] = d;
            c[4] = e;
        }

        #endregion

        #region Recorded

        // What was last set, to leave out what wouldn't change anything.
        private const int uniform_bindings = 8;
        private static readonly (int buffer, int offset, int size)[] uniform_ranges = new (int, int, int)[uniform_bindings];

        /// <summary>Anything that's not known to have been set.</summary>
        private const int unknown = int.MinValue;

        /// <summary>Where to find what in <see cref="state"/>.</summary>
        private static class Slot
        {
            public const int ACTIVE_TEXTURE = 0;
            public const int PROGRAM = 1;
            public const int VERTEX_ARRAY = 2;
            public const int FRAMEBUFFER = 3;
            public const int BLEND = 4;
            public const int SCISSOR_TEST = 5;
            public const int DEPTH_TEST = 6;
            public const int STENCIL_TEST = 7;
            public const int BLEND_EQUATION = 8;
            public const int BLEND_FUNC = 10;
            public const int SCISSOR = 14;
            public const int VIEWPORT = 18;
            public const int COLOR_MASK = 22;
            public const int DEPTH_MASK = 26;
            public const int DEPTH_FUNC = 27;
            public const int STENCIL_FUNC = 28;
            public const int STENCIL_OP = 31;
            public const int TEXTURES = 34;
            public const int COUNT = TEXTURES + texture_units;
        }

        private const int texture_units = 16;

        private static readonly int[] state = Enumerable.Repeat(unknown, Slot.COUNT).ToArray();

        private static bool set(int slot, int value)
        {
            ref int current = ref state[slot];
            if (current == value)
                return false;

            current = value;
            return true;
        }

        private static bool set(int slot, int a, int b) => set(slot, a) | set(slot + 1, b);
        private static bool set(int slot, int a, int b, int c) => set(slot, a) | set(slot + 1, b) | set(slot + 2, c);
        private static bool set(int slot, int a, int b, int c, int d) => set(slot, a, b) | set(slot + 2, c, d);

        /// <summary>Deleting something unbinds it, and its name may then be given to something else.</summary>
        private static void forget(int slot, int name)
        {
            if (state[slot] == name)
                state[slot] = unknown;
        }

        private static void forgetTexture(int name)
        {
            // It's not possible to know which of the recordings use it.
            GLRecording.InvalidateAll();

            for (int i = 0; i < texture_units; i++)
                forget(Slot.TEXTURES + i, name);
        }

        public static void ActiveTexture(TextureUnit texture)
        {
            if (set(Slot.ACTIVE_TEXTURE, (int)texture))
                record(Command.ActiveTexture, 1)[1] = (int)texture;
        }

        public static void BindTexture(TextureTarget target, int texture)
        {
            int unit = state[Slot.ACTIVE_TEXTURE] - (int)TextureUnit.Texture0;

            if (target == TextureTarget.Texture2D && unit >= 0 && unit < texture_units && !set(Slot.TEXTURES + unit, texture))
                return;

            record(Command.BindTexture, (int)target, texture);
        }

        public static void BindVertexArray(int array)
        {
            if (set(Slot.VERTEX_ARRAY, array))
                record(Command.BindVertexArray, 1)[1] = array;
        }

        public static void UseProgram(int value)
        {
            if (set(Slot.PROGRAM, value))
                record(Command.UseProgram, 1)[1] = value;
        }

        public static void BindFramebuffer(FramebufferTarget target, int value)
        {
            if (target != FramebufferTarget.Framebuffer)
                state[Slot.FRAMEBUFFER] = unknown;
            else if (!set(Slot.FRAMEBUFFER, value))
                return;

            record(Command.BindFramebuffer, (int)target, value);
        }

        public static void BindUniformRange(int index, int buffer, int offset, int size)
        {
            if (index < uniform_bindings)
            {
                ref var current = ref uniform_ranges[index];
                if (current.offset == offset && current.buffer == buffer && current.size == size)
                    return;

                current = (buffer, offset, size);
            }

            int* c = record(Command.BindBufferRange, 5);
            c[1] = (int)BufferRangeTarget.UniformBuffer;
            c[2] = index;
            c[3] = buffer;
            c[4] = offset;
            c[5] = size;
        }

        public static void BindBufferBase(BufferRangeTarget target, int index, int buffer)
        {
            if (index < uniform_bindings)
                uniform_ranges[index] = default;
            record(Command.BindBufferBase, (int)target, index, buffer);
        }

        public static void DrawElements(PrimitiveType mode, int count, DrawElementsType type, int offset) => record(Command.DrawElements, (int)mode, count, (int)type, offset);
        public static void DrawArrays(PrimitiveType mode, int first, int count) => record(Command.DrawArrays, (int)mode, first, count);

        public static void BindBuffer(BufferTarget target, int buffer) => record(Command.BindBuffer, (int)target, buffer);
        public static void BindRenderbuffer(RenderbufferTarget target, int renderbuffer) => record(Command.BindRenderbuffer, (int)target, renderbuffer);

        public static void BlendEquationSeparate(BlendEquationMode modeRgb, BlendEquationMode modeAlpha)
        {
            if (set(Slot.BLEND_EQUATION, (int)modeRgb, (int)modeAlpha))
                record(Command.BlendEquationSeparate, (int)modeRgb, (int)modeAlpha);
        }

        public static void BlendFuncSeparate(BlendingFactorSrc sourceRgb, BlendingFactorDest destinationRgb, BlendingFactorSrc sourceAlpha, BlendingFactorDest destinationAlpha)
        {
            if (set(Slot.BLEND_FUNC, (int)sourceRgb, (int)destinationRgb, (int)sourceAlpha, (int)destinationAlpha))
                record(Command.BlendFuncSeparate, (int)sourceRgb, (int)destinationRgb, (int)sourceAlpha, (int)destinationAlpha);
        }

        public static void Clear(ClearBufferMask mask) => record(Command.Clear, 1)[1] = (int)mask;
        public static void ClearStencil(int stencil) => record(Command.ClearStencil, 1)[1] = stencil;
        public static void ClearDepth(float depth) => record(Command.ClearDepth, 1)[1] = BitConverter.SingleToInt32Bits(depth);

        public static void ClearColor(Color4 colour) => record(Command.ClearColor, BitConverter.SingleToInt32Bits(colour.R), BitConverter.SingleToInt32Bits(colour.G),
            BitConverter.SingleToInt32Bits(colour.B), BitConverter.SingleToInt32Bits(colour.A));

        public static void ColorMask(bool r, bool g, bool b, bool a)
        {
            if (set(Slot.COLOR_MASK, toByte(r), toByte(g), toByte(b), toByte(a)))
                record(Command.ColorMask, toByte(r), toByte(g), toByte(b), toByte(a));
        }

        public static void DepthMask(bool flag)
        {
            if (set(Slot.DEPTH_MASK, toByte(flag)))
                record(Command.DepthMask, 1)[1] = toByte(flag);
        }

        public static void DepthFunc(DepthFunction func)
        {
            if (set(Slot.DEPTH_FUNC, (int)func))
                record(Command.DepthFunc, 1)[1] = (int)func;
        }

        private static int slotOf(EnableCap cap) => cap switch
        {
            EnableCap.Blend => Slot.BLEND,
            EnableCap.ScissorTest => Slot.SCISSOR_TEST,
            EnableCap.DepthTest => Slot.DEPTH_TEST,
            EnableCap.StencilTest => Slot.STENCIL_TEST,
            _ => throw new NotSupportedException($"Add a slot for {cap}."),
        };

        public static void Disable(EnableCap cap)
        {
            if (set(slotOf(cap), 0))
                record(Command.Disable, 1)[1] = (int)cap;
        }

        public static void Enable(EnableCap cap)
        {
            if (set(slotOf(cap), 1))
                record(Command.Enable, 1)[1] = (int)cap;
        }

        public static void EnableVertexAttribArray(int index) => record(Command.EnableVertexAttribArray, 1)[1] = index;

        public static void InvalidateFramebuffer(FramebufferTarget target, int count, ref FramebufferAttachment attachments)
        {
            for (int i = 0; i < count; i++)
                record(Command.InvalidateFramebuffer, (int)target, (int)Unsafe.Add(ref attachments, i));
        }

        public static void RenderbufferStorage(RenderbufferTarget target, RenderbufferInternalFormat format, int width, int height)
            => record(Command.RenderbufferStorage, (int)target, (int)format, width, height);

        public static void Scissor(int x, int y, int width, int height)
        {
            if (set(Slot.SCISSOR, x, y, width, height))
                record(Command.Scissor, x, y, width, height);
        }

        public static void StencilFunc(StencilFunction func, int reference, int mask)
        {
            if (set(Slot.STENCIL_FUNC, (int)func, reference, mask))
                record(Command.StencilFunc, (int)func, reference, mask);
        }

        public static void StencilOp(ES.StencilOp fail, ES.StencilOp depthFail, ES.StencilOp pass)
        {
            if (set(Slot.STENCIL_OP, (int)fail, (int)depthFail, (int)pass))
                record(Command.StencilOp, (int)fail, (int)depthFail, (int)pass);
        }

        public static void TexParameter(TextureTarget target, TextureParameterName name, int param) => record(Command.TexParameter, (int)target, (int)name, param);
        public static void Uniform1(int location, int value) => record(Command.Uniform1, location, value);
        public static void UniformBlockBinding(int program, int index, int binding) => record(Command.UniformBlockBinding, program, index, binding);

        public static void Viewport(int x, int y, int width, int height)
        {
            if (set(Slot.VIEWPORT, x, y, width, height))
                record(Command.Viewport, x, y, width, height);
        }

        public static void VertexAttribPointer(int index, int size, VertexAttribPointerType type, bool normalized, int stride, IntPtr offset)
        {
            int* c = record(Command.VertexAttribPointer, 6);
            c[1] = index;
            c[2] = size;
            c[3] = (int)type;
            c[4] = toByte(normalized);
            c[5] = stride;
            c[6] = (int)offset;
        }

        public static void VertexAttribIPointer(int index, int size, VertexAttribIntegerType type, int stride, IntPtr offset)
        {
            int* c = record(Command.VertexAttribIPointer, 5);
            c[1] = index;
            c[2] = size;
            c[3] = (int)type;
            c[4] = stride;
            c[5] = (int)offset;
        }

        private static byte toByte(bool value) => value ? (byte)1 : (byte)0;

        #endregion

        #region Repeating

        // Upholds the illusion of what was recorded elsewhere having been called just now, with everything else remaining as it was.

        /// <summary>Where the next command goes.</summary>
        public static int Position => length;

        public static void CopyState(ref int[]? target)
        {
            target ??= new int[Slot.COUNT];
            state.CopyTo(target, 0);
        }

        private static int[]? before;

        /// <summary>Copies what was recorded since the given position.</summary>
        /// <returns>Whether all of that is supported by <see cref="Repeat"/>.</returns>
        public static bool TryCopyCommands(int start, ArrayStorage<int> target)
        {
            for (int i = start; i < length; i += lengths[commands[i]])
            {
                if ((Command)commands[i] is Command.DrawArrays or Command.BindBufferBase)
                    return false;
            }

            target.Set(new ReadOnlySpan<int>(commands + start, length - start));
            return true;
        }

        /// <summary>Uniforms have to be bound again before they are used by the next draw call.</summary>
        public static void ForgetUniforms() => Array.Fill(uniform_ranges, default);

        /// <summary>Records everything that is currently set once more, for what follows to not depend on what came before.</summary>
        /// <returns>Whether that is possible.</returns>
        public static bool RecordState()
        {
            int active = state[Slot.ACTIVE_TEXTURE];
            if (active == unknown || state[Slot.PROGRAM] == unknown || state[Slot.FRAMEBUFFER] == unknown || state[Slot.SCISSOR] == unknown || state[Slot.BLEND_FUNC] == unknown)
                return false;

            CopyState(ref before);
            Array.Fill(state, unknown);
            applyState(before!);
            ForgetUniforms();
            return true;
        }

        /// <summary>Whether something recorded with the given state in the beginning can be repeated now.</summary>
        public static bool CanRepeat(int[] start)
        {
            for (int i = 0; i < start.Length; i++)
            {
                switch (i)
                {
                    // Has to be drawn into the same thing.
                    case Slot.FRAMEBUFFER:
                    case >= Slot.VIEWPORT and < Slot.VIEWPORT + 4:
                        if (state[i] != start[i])
                            return false;
                        break;

                    default:
                        if (i != Slot.VERTEX_ARRAY && (state[i] == unknown) != (start[i] == unknown))
                            return false;
                        break;
                }
            }

            return true;
        }

        /// <param name="recorded">Commands starting with those of <see cref="RecordState"/>.</param>
        /// <param name="end">The state after the last one.</param>
        /// <param name="vertexArray">The one to use.</param>
        /// <param name="indexOffset">How much further the vertices are, in bytes of indices.</param>
        /// <param name="uniformOffset">How much further the uniforms are, in bytes.</param>
        public static void Repeat(ReadOnlySpan<int> recorded, int[] end, int vertexArray, int indexOffset, int uniformOffset)
        {
            int* start = commands + length;
            recorded.CopyTo(new Span<int>(start, recorded.Length));
            length += recorded.Length;

            for (int* c = start, last = commands + length; c < last; c += lengths[*c])
            {
                switch ((Command)(*c))
                {
                    case Command.DrawElements:
                        c[4] += indexOffset;
                        break;

                    case Command.BindBufferRange:
                        c[4] += uniformOffset;
                        break;

                    case Command.BindVertexArray:
                        c[1] = vertexArray;
                        break;
                }
            }

            CopyState(ref before);
            end.CopyTo(state, 0);
            state[Slot.VERTEX_ARRAY] = vertexArray;
            applyState(before!);
            ForgetUniforms();
        }

        /// <summary>Whether there's enough room left for this many commands.</summary>
        public static bool HasRoom(int size) => length + size < capacity - 512;

        private static void applyState(int[] target)
        {
            fixed (int* t = target)
            {
                for (int i = 0; i < texture_units; i++)
                {
                    int texture = t[Slot.TEXTURES + i];

                    if (texture != unknown && texture != state[Slot.TEXTURES + i])
                    {
                        ActiveTexture(TextureUnit.Texture0 + i);
                        BindTexture(TextureTarget.Texture2D, texture);
                    }
                }

                if (t[Slot.ACTIVE_TEXTURE] != unknown)
                    ActiveTexture((TextureUnit)t[Slot.ACTIVE_TEXTURE]);
                if (t[Slot.PROGRAM] != unknown)
                    UseProgram(t[Slot.PROGRAM]);
                if (t[Slot.VERTEX_ARRAY] != unknown)
                    BindVertexArray(t[Slot.VERTEX_ARRAY]);
                if (t[Slot.FRAMEBUFFER] != unknown)
                    BindFramebuffer(FramebufferTarget.Framebuffer, t[Slot.FRAMEBUFFER]);

                applyCap(EnableCap.Blend, t[Slot.BLEND]);
                applyCap(EnableCap.ScissorTest, t[Slot.SCISSOR_TEST]);
                applyCap(EnableCap.DepthTest, t[Slot.DEPTH_TEST]);
                applyCap(EnableCap.StencilTest, t[Slot.STENCIL_TEST]);

                int* v = t + Slot.BLEND_EQUATION;
                if (*v != unknown)
                    BlendEquationSeparate((BlendEquationMode)v[0], (BlendEquationMode)v[1]);
                v = t + Slot.BLEND_FUNC;
                if (*v != unknown)
                    BlendFuncSeparate((BlendingFactorSrc)v[0], (BlendingFactorDest)v[1], (BlendingFactorSrc)v[2], (BlendingFactorDest)v[3]);
                v = t + Slot.SCISSOR;
                if (*v != unknown)
                    Scissor(v[0], v[1], v[2], v[3]);
                v = t + Slot.VIEWPORT;
                if (*v != unknown)
                    Viewport(v[0], v[1], v[2], v[3]);
                v = t + Slot.COLOR_MASK;
                if (*v != unknown)
                    ColorMask(v[0] != 0, v[1] != 0, v[2] != 0, v[3] != 0);
                if (t[Slot.DEPTH_MASK] != unknown)
                    DepthMask(t[Slot.DEPTH_MASK] != 0);
                if (t[Slot.DEPTH_FUNC] != unknown)
                    DepthFunc((DepthFunction)t[Slot.DEPTH_FUNC]);
                v = t + Slot.STENCIL_FUNC;
                if (*v != unknown)
                    StencilFunc((StencilFunction)v[0], v[1], v[2]);
                v = t + Slot.STENCIL_OP;
                if (*v != unknown)
                    StencilOp((ES.StencilOp)v[0], (ES.StencilOp)v[1], (ES.StencilOp)v[2]);
            }
        }

        private static void applyCap(EnableCap cap, int value)
        {
            if (value == unknown)
                return;

            if (value != 0)
                Enable(cap);
            else
                Disable(cap);
        }

        #endregion

        #region Executed immediately

        [DllImport(lib)]
        private static extern void glAttachShader(int program, int shader);

        public static void AttachShader(int program, int shader)
        {
            Submit();
            glAttachShader(program, shader);
        }

        [DllImport(lib)]
        private static extern void glCompileShader(int shader);

        public static void CompileShader(int shader)
        {
            Submit();
            glCompileShader(shader);
        }

        [DllImport(lib)]
        private static extern int glCreateProgram();

        public static int CreateProgram() => glCreateProgram();

        [DllImport(lib)]
        private static extern int glCreateShader(ShaderType type);

        public static int CreateShader(ShaderType type) => glCreateShader(type);

        [DllImport(lib)]
        private static extern void glDeleteProgram(int program);

        public static void DeleteProgram(int program)
        {
            Submit();
            forget(Slot.PROGRAM, program);
            GLRecording.InvalidateAll();
            glDeleteProgram(program);
        }

        [DllImport(lib)]
        private static extern void glDeleteShader(int shader);

        public static void DeleteShader(int shader)
        {
            Submit();
            glDeleteShader(shader);
        }

        [DllImport(lib)]
        private static extern void glDetachShader(int program, int shader);

        public static void DetachShader(int program, int shader)
        {
            Submit();
            glDetachShader(program, shader);
        }

        [DllImport(lib)]
        private static extern void glFinish();

        public static void Finish()
        {
            Submit();
            glFinish();
        }

        [DllImport(lib)]
        private static extern void glFramebufferRenderbuffer(FramebufferTarget target, FramebufferAttachment attachment, RenderbufferTarget renderbufferTarget, int renderbuffer);

        public static void FramebufferRenderbuffer(FramebufferTarget target, FramebufferAttachment attachment, RenderbufferTarget renderbufferTarget, int renderbuffer)
        {
            Submit();
            glFramebufferRenderbuffer(target, attachment, renderbufferTarget, renderbuffer);
        }

        [DllImport(lib)]
        private static extern void glFramebufferTexture2D(FramebufferTarget target, FramebufferAttachment attachment, TextureTarget2d textureTarget, int texture, int level);

        public static void FramebufferTexture2D(FramebufferTarget target, FramebufferAttachment attachment, TextureTarget2d textureTarget, int texture, int level)
        {
            Submit();
            glFramebufferTexture2D(target, attachment, textureTarget, texture, level);
        }

        [DllImport(lib)]
        private static extern void glGenerateMipmap(TextureTarget target);

        public static void GenerateMipmap(TextureTarget target)
        {
            Submit();
            glGenerateMipmap(target);
        }

        [DllImport(lib)]
        private static extern void glHint(HintTarget target, HintMode mode);

        public static void Hint(HintTarget target, HintMode mode)
        {
            Submit();
            glHint(target, mode);
        }

        [DllImport(lib)]
        private static extern void glLinkProgram(int program);

        public static void LinkProgram(int program)
        {
            Submit();
            glLinkProgram(program);
        }

        [DllImport(lib)]
        private static extern void glPixelStorei(PixelStoreParameter name, int param);

        public static void PixelStore(PixelStoreParameter name, int param)
        {
            Submit();
            glPixelStorei(name, param);
        }

        [DllImport(lib)]
        private static extern void glUniform1f(int location, float value);

        public static void Uniform1(int location, float value)
        {
            Submit();
            glUniform1f(location, value);
        }

        #endregion

        #region Buffers and textures

        [DllImport(lib)]
        private static extern void glBufferData(BufferTarget target, IntPtr size, void* data, BufferUsageHint usage);

        [DllImport(lib)]
        private static extern void glBufferSubData(BufferTarget target, IntPtr offset, IntPtr size, void* data);

        public static void BufferData<T>(BufferTarget target, IntPtr size, ref T data, BufferUsageHint usage) where T : struct
        {
            Submit();
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref data))
                glBufferData(target, size, pointer, usage);
        }

        public static void BufferData<T>(BufferTarget target, IntPtr size, T[] data, BufferUsageHint usage) where T : struct
            => BufferData(target, size, ref MemoryMarshal.GetArrayDataReference(data), usage);

        public static void BufferSubData<T>(BufferTarget target, IntPtr offset, IntPtr size, ref T data) where T : struct
        {
            Submit();
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref data))
                glBufferSubData(target, offset, size, pointer);
        }

        [DllImport(lib)]
        private static extern void glTexImage2D(TextureTarget2d target, int level, int internalFormat, int width, int height, int border, PixelFormat format, PixelType type, void* pixels);

        [DllImport(lib)]
        private static extern void glTexSubImage2D(TextureTarget2d target, int level, int x, int y, int width, int height, PixelFormat format, PixelType type, void* pixels);

        [DllImport(lib)]
        private static extern void glReadPixels(int x, int y, int width, int height, PixelFormat format, PixelType type, void* pixels);

        public static void TexImage2D(TextureTarget2d target, int level, TextureComponentCount internalFormat, int width, int height, int border, PixelFormat format, PixelType type, IntPtr pixels)
        {
            Submit();
            glTexImage2D(target, level, (int)internalFormat, width, height, border, format, type, (void*)pixels);
        }

        public static void TexImage2D<T>(TextureTarget2d target, int level, TextureComponentCount internalFormat, int width, int height, int border, PixelFormat format, PixelType type, ref T pixels)
            where T : struct
        {
            Submit();
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref pixels))
                glTexImage2D(target, level, (int)internalFormat, width, height, border, format, type, pointer);
        }

        public static void TexSubImage2D(TextureTarget2d target, int level, int x, int y, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
        {
            Submit();
            glTexSubImage2D(target, level, x, y, width, height, format, type, (void*)pixels);
        }

        public static void TexSubImage2D<T>(TextureTarget2d target, int level, int x, int y, int width, int height, PixelFormat format, PixelType type, ref T pixels) where T : struct
        {
            Submit();
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref pixels))
                glTexSubImage2D(target, level, x, y, width, height, format, type, pointer);
        }

        public static void ReadPixels<T>(int x, int y, int width, int height, PixelFormat format, PixelType type, ref T pixels) where T : struct
        {
            Submit();
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref pixels))
                glReadPixels(x, y, width, height, format, type, pointer);
        }

        #endregion

        #region Uniforms

        [DllImport(lib)]
        private static extern void glUniform2fv(int location, int count, float* value);

        [DllImport(lib)]
        private static extern void glUniform3fv(int location, int count, float* value);

        [DllImport(lib)]
        private static extern void glUniform4fv(int location, int count, float* value);

        [DllImport(lib)]
        private static extern void glUniformMatrix2fv(int location, int count, byte transpose, float* value);

        [DllImport(lib)]
        private static extern void glUniformMatrix3fv(int location, int count, byte transpose, float* value);

        [DllImport(lib)]
        private static extern void glUniformMatrix4fv(int location, int count, byte transpose, float* value);

        public static void Uniform2(int location, ref Vector2 value)
        {
            Submit();
            fixed (Vector2* pointer = &value) glUniform2fv(location, 1, (float*)pointer);
        }

        public static void Uniform3(int location, ref Vector3 value)
        {
            Submit();
            fixed (Vector3* pointer = &value) glUniform3fv(location, 1, (float*)pointer);
        }

        public static void Uniform4(int location, ref Vector4 value)
        {
            Submit();
            fixed (Vector4* pointer = &value) glUniform4fv(location, 1, (float*)pointer);
        }

        public static void UniformMatrix2(int location, bool transpose, ref Matrix2 value)
        {
            Submit();
            fixed (Matrix2* pointer = &value) glUniformMatrix2fv(location, 1, toByte(transpose), (float*)pointer);
        }

        public static void UniformMatrix3(int location, bool transpose, ref Matrix3 value)
        {
            Submit();
            fixed (Matrix3* pointer = &value) glUniformMatrix3fv(location, 1, toByte(transpose), (float*)pointer);
        }

        public static void UniformMatrix4(int location, bool transpose, ref Matrix4 value)
        {
            Submit();
            fixed (Matrix4* pointer = &value) glUniformMatrix4fv(location, 1, toByte(transpose), (float*)pointer);
        }

        #endregion

        #region Object creation and deletion

        [DllImport(lib)]
        private static extern void glGenBuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glGenFramebuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glGenRenderbuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glGenTextures(int count, int* names);

        [DllImport(lib)]
        private static extern void glGenVertexArrays(int count, int* names);

        [DllImport(lib)]
        private static extern void glDeleteBuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glDeleteFramebuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glDeleteRenderbuffers(int count, int* names);

        [DllImport(lib)]
        private static extern void glDeleteTextures(int count, int* names);

        [DllImport(lib)]
        private static extern void glDeleteVertexArrays(int count, int* names);

        public static int GenBuffer()
        {
            int name;
            glGenBuffers(1, &name);
            return name;
        }

        public static void GenBuffers(int count, out int name) => name = GenBuffer();

        public static int GenFramebuffer()
        {
            int name;
            glGenFramebuffers(1, &name);
            return name;
        }

        public static int GenRenderbuffer()
        {
            int name;
            glGenRenderbuffers(1, &name);
            return name;
        }

        public static int GenVertexArray()
        {
            int name;
            glGenVertexArrays(1, &name);
            return name;
        }

        public static void GenTextures(int count, int[] names)
        {
            fixed (int* pointer = names) glGenTextures(count, pointer);
        }

        public static void DeleteBuffer(int name)
        {
            Submit();
            Array.Fill(uniform_ranges, default);
            GLRecording.InvalidateAll();
            glDeleteBuffers(1, &name);
        }

        public static void DeleteFramebuffer(int name)
        {
            Submit();
            forget(Slot.FRAMEBUFFER, name);
            GLRecording.InvalidateAll();
            glDeleteFramebuffers(1, &name);
        }

        public static void DeleteRenderbuffer(int name)
        {
            Submit();
            glDeleteRenderbuffers(1, &name);
        }

        public static void DeleteVertexArray(int name)
        {
            Submit();
            forget(Slot.VERTEX_ARRAY, name);
            GLRecording.InvalidateAll();
            glDeleteVertexArrays(1, &name);
        }

        public static void DeleteTextures(int count, int[] names)
        {
            Submit();
            for (int i = 0; i < count; i++)
                forgetTexture(names[i]);
            fixed (int* pointer = names) glDeleteTextures(count, pointer);
        }

        #endregion

        #region Queries

        [DllImport(lib)]
        private static extern void glGetIntegerv(int name, int* value);

        [DllImport(lib)]
        private static extern byte* glGetString(int name);

        [DllImport(lib)]
        private static extern byte* glGetStringi(int name, int index);

        [DllImport(lib)]
        private static extern void glGetProgramiv(int program, int name, int* value);

        [DllImport(lib)]
        private static extern void glGetShaderiv(int shader, int name, int* value);

        [DllImport(lib)]
        private static extern void glGetProgramInfoLog(int program, int size, int* length, byte* log);

        [DllImport(lib)]
        private static extern void glGetShaderInfoLog(int shader, int size, int* length, byte* log);

        [DllImport(lib)]
        private static extern int glGetUniformLocation(int program, byte* name);

        [DllImport(lib)]
        private static extern int glGetUniformBlockIndex(int program, byte* name);

        [DllImport(lib)]
        private static extern void glShaderSource(int shader, int count, byte** sources, int* lengths);

        public static int GetInteger(GetPName name)
        {
            int value;
            glGetIntegerv((int)name, &value);
            return value;
        }

        public static void GetInteger(All name, out int value) => value = GetInteger((GetPName)name);

        public static string GetString(StringName name) => Marshal.PtrToStringUTF8((IntPtr)glGetString((int)name)) ?? string.Empty;
        public static string GetString(StringNameIndexed name, int index) => Marshal.PtrToStringUTF8((IntPtr)glGetStringi((int)name, index)) ?? string.Empty;

        public static void GetProgram(int program, GetProgramParameterName name, out int value)
        {
            fixed (int* pointer = &value) glGetProgramiv(program, (int)name, pointer);
        }

        public static void GetShader(int shader, ShaderParameter name, out int value)
        {
            fixed (int* pointer = &value) glGetShaderiv(shader, (int)name, pointer);
        }

        public static string GetProgramInfoLog(int program)
        {
            GetProgram(program, GetProgramParameterName.InfoLogLength, out int size);
            byte[] log = new byte[size + 1];
            int length;
            fixed (byte* pointer = log) glGetProgramInfoLog(program, log.Length, &length, pointer);
            return Encoding.UTF8.GetString(log, 0, length);
        }

        public static string GetShaderInfoLog(int shader)
        {
            GetShader(shader, ShaderParameter.InfoLogLength, out int size);
            byte[] log = new byte[size + 1];
            int length;
            fixed (byte* pointer = log) glGetShaderInfoLog(shader, log.Length, &length, pointer);
            return Encoding.UTF8.GetString(log, 0, length);
        }

        public static int GetUniformLocation(int program, string name)
        {
            fixed (byte* pointer = nullTerminated(name)) return glGetUniformLocation(program, pointer);
        }

        public static int GetUniformBlockIndex(int program, string name)
        {
            fixed (byte* pointer = nullTerminated(name)) return glGetUniformBlockIndex(program, pointer);
        }

        public static void ShaderSource(int shader, string source)
        {
            fixed (byte* pointer = nullTerminated(source)) glShaderSource(shader, 1, &pointer, null);
        }

        private static byte[] nullTerminated(string value) => Encoding.UTF8.GetBytes(value + '\0');

        #endregion
    }
}

namespace osuTK.Graphics.ES30
{
    /// <summary>Lets upstream's SDL windows compile, which load entry points into instances of these classes. Never instantiated here.</summary>
    internal abstract class BindingsStub : GraphicsBindingsBase
    {
        protected override object SyncRoot => this;
    }
}

namespace osuTK.Graphics.OpenGL
{
    /// <summary>Desktop-only functionality, which upstream only uses after checking for its presence.</summary>
    internal class GL : ES.BindingsStub
    {
        public static void ClearDepth(double depth) => ES.GL.ClearDepth((float)depth);

        public static void BindBufferBase(BufferRangeTarget target, int index, int buffer) => throw new PlatformNotSupportedException();
        public static int GetProgramResourceIndex(int program, ProgramInterface programInterface, string name) => throw new PlatformNotSupportedException();
        public static void ShaderStorageBlockBinding(int program, int index, int binding) => throw new PlatformNotSupportedException();
    }
}
