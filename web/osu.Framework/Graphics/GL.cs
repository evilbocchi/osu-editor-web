// The renderer upstream is written against osuTK's OpenGL ES bindings, which look up every entry point by name at runtime and
// call through function pointers. Neither is possible in WebAssembly, where calls need to be known when linking. The classes below
// have the same full names as osuTK's, and being part of this compilation they take precedence over the ones in the package.
//
// If an upstream update uses a function which isn't here, compilation will fail naming it. Add it to the appropriate section.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ES = osuTK.Graphics.ES30;

namespace osuTK.Graphics.ES30
{
    internal unsafe class GL : BindingsStub
    {
        private const string lib = "gl";

        #region Direct imports

        [DllImport(lib, EntryPoint = "glActiveTexture")]
        public static extern void ActiveTexture(TextureUnit texture);

        [DllImport(lib, EntryPoint = "glAttachShader")]
        public static extern void AttachShader(int program, int shader);

        [DllImport(lib, EntryPoint = "glBindBuffer")]
        public static extern void BindBuffer(BufferTarget target, int buffer);

        [DllImport(lib, EntryPoint = "glBindBufferBase")]
        public static extern void BindBufferBase(BufferRangeTarget target, int index, int buffer);

        [DllImport(lib, EntryPoint = "glBindFramebuffer")]
        public static extern void BindFramebuffer(FramebufferTarget target, int framebuffer);

        [DllImport(lib, EntryPoint = "glBindRenderbuffer")]
        public static extern void BindRenderbuffer(RenderbufferTarget target, int renderbuffer);

        [DllImport(lib, EntryPoint = "glBindTexture")]
        public static extern void BindTexture(TextureTarget target, int texture);

        [DllImport(lib, EntryPoint = "glBindVertexArray")]
        public static extern void BindVertexArray(int array);

        [DllImport(lib, EntryPoint = "glBlendEquationSeparate")]
        public static extern void BlendEquationSeparate(BlendEquationMode modeRgb, BlendEquationMode modeAlpha);

        [DllImport(lib, EntryPoint = "glBlendFuncSeparate")]
        public static extern void BlendFuncSeparate(BlendingFactorSrc sourceRgb, BlendingFactorDest destinationRgb, BlendingFactorSrc sourceAlpha, BlendingFactorDest destinationAlpha);

        [DllImport(lib, EntryPoint = "glClear")]
        public static extern void Clear(ClearBufferMask mask);

        [DllImport(lib, EntryPoint = "glClearStencil")]
        public static extern void ClearStencil(int stencil);

        [DllImport(lib, EntryPoint = "glCompileShader")]
        public static extern void CompileShader(int shader);

        [DllImport(lib, EntryPoint = "glCreateProgram")]
        public static extern int CreateProgram();

        [DllImport(lib, EntryPoint = "glCreateShader")]
        public static extern int CreateShader(ShaderType type);

        [DllImport(lib, EntryPoint = "glDeleteProgram")]
        public static extern void DeleteProgram(int program);

        [DllImport(lib, EntryPoint = "glDeleteShader")]
        public static extern void DeleteShader(int shader);

        [DllImport(lib, EntryPoint = "glDepthFunc")]
        public static extern void DepthFunc(DepthFunction func);

        [DllImport(lib, EntryPoint = "glDetachShader")]
        public static extern void DetachShader(int program, int shader);

        [DllImport(lib, EntryPoint = "glDisable")]
        public static extern void Disable(EnableCap cap);

        [DllImport(lib, EntryPoint = "glEnable")]
        public static extern void Enable(EnableCap cap);

        [DllImport(lib, EntryPoint = "glEnableVertexAttribArray")]
        public static extern void EnableVertexAttribArray(int index);

        [DllImport(lib, EntryPoint = "glFinish")]
        public static extern void Finish();

        [DllImport(lib, EntryPoint = "glFramebufferRenderbuffer")]
        public static extern void FramebufferRenderbuffer(FramebufferTarget target, FramebufferAttachment attachment, RenderbufferTarget renderbufferTarget, int renderbuffer);

        [DllImport(lib, EntryPoint = "glFramebufferTexture2D")]
        public static extern void FramebufferTexture2D(FramebufferTarget target, FramebufferAttachment attachment, TextureTarget2d textureTarget, int texture, int level);

        [DllImport(lib, EntryPoint = "glGenerateMipmap")]
        public static extern void GenerateMipmap(TextureTarget target);

        [DllImport(lib, EntryPoint = "glHint")]
        public static extern void Hint(HintTarget target, HintMode mode);

        [DllImport(lib, EntryPoint = "glLinkProgram")]
        public static extern void LinkProgram(int program);

        [DllImport(lib, EntryPoint = "glPixelStorei")]
        public static extern void PixelStore(PixelStoreParameter name, int param);

        [DllImport(lib, EntryPoint = "glRenderbufferStorage")]
        public static extern void RenderbufferStorage(RenderbufferTarget target, RenderbufferInternalFormat format, int width, int height);

        [DllImport(lib, EntryPoint = "glScissor")]
        public static extern void Scissor(int x, int y, int width, int height);

        [DllImport(lib, EntryPoint = "glStencilFunc")]
        public static extern void StencilFunc(StencilFunction func, int reference, int mask);

        [DllImport(lib, EntryPoint = "glStencilOp")]
        public static extern void StencilOp(ES.StencilOp fail, ES.StencilOp depthFail, ES.StencilOp pass);

        [DllImport(lib, EntryPoint = "glTexParameteri")]
        public static extern void TexParameter(TextureTarget target, TextureParameterName name, int param);

        [DllImport(lib, EntryPoint = "glUniform1i")]
        public static extern void Uniform1(int location, int value);

        [DllImport(lib, EntryPoint = "glUniform1f")]
        public static extern void Uniform1(int location, float value);

        [DllImport(lib, EntryPoint = "glUniformBlockBinding")]
        public static extern void UniformBlockBinding(int program, int index, int binding);

        [DllImport(lib, EntryPoint = "glUseProgram")]
        public static extern void UseProgram(int program);

        [DllImport(lib, EntryPoint = "glViewport")]
        public static extern void Viewport(int x, int y, int width, int height);

        #endregion

        #region Differing signatures

        [DllImport(lib)]
        private static extern void glClearDepthf(float depth);

        public static void ClearDepth(float depth) => glClearDepthf(depth);

        [DllImport(lib)]
        private static extern void glClearColor(float r, float g, float b, float a);

        public static void ClearColor(Color4 colour) => glClearColor(colour.R, colour.G, colour.B, colour.A);

        [DllImport(lib)]
        private static extern void glColorMask(byte r, byte g, byte b, byte a);

        public static void ColorMask(bool r, bool g, bool b, bool a) => glColorMask(toByte(r), toByte(g), toByte(b), toByte(a));

        [DllImport(lib)]
        private static extern void glDepthMask(byte flag);

        public static void DepthMask(bool flag) => glDepthMask(toByte(flag));

        [DllImport(lib)]
        private static extern void glDrawElements(PrimitiveType mode, int count, DrawElementsType type, IntPtr indices);

        public static void DrawElements(PrimitiveType mode, int count, DrawElementsType type, int offset) => glDrawElements(mode, count, type, offset);

        [DllImport(lib)]
        private static extern void glInvalidateFramebuffer(FramebufferTarget target, int count, FramebufferAttachment* attachments);

        public static void InvalidateFramebuffer(FramebufferTarget target, int count, ref FramebufferAttachment attachments)
        {
            fixed (FramebufferAttachment* pointer = &attachments)
                glInvalidateFramebuffer(target, count, pointer);
        }

        [DllImport(lib)]
        private static extern void glVertexAttribPointer(int index, int size, VertexAttribPointerType type, byte normalized, int stride, IntPtr offset);

        public static void VertexAttribPointer(int index, int size, VertexAttribPointerType type, bool normalized, int stride, IntPtr offset)
            => glVertexAttribPointer(index, size, type, toByte(normalized), stride, offset);

        [DllImport(lib)]
        private static extern void glVertexAttribIPointer(int index, int size, VertexAttribIntegerType type, int stride, IntPtr offset);

        public static void VertexAttribIPointer(int index, int size, VertexAttribIntegerType type, int stride, IntPtr offset)
            => glVertexAttribIPointer(index, size, type, stride, offset);

        private static byte toByte(bool value) => value ? (byte)1 : (byte)0;

        #endregion

        #region Buffers and textures

        [DllImport(lib)]
        private static extern void glBufferData(BufferTarget target, IntPtr size, void* data, BufferUsageHint usage);

        [DllImport(lib)]
        private static extern void glBufferSubData(BufferTarget target, IntPtr offset, IntPtr size, void* data);

        public static void BufferData<T>(BufferTarget target, IntPtr size, ref T data, BufferUsageHint usage) where T : struct
        {
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref data))
                glBufferData(target, size, pointer, usage);
        }

        public static void BufferData<T>(BufferTarget target, IntPtr size, T[] data, BufferUsageHint usage) where T : struct
            => BufferData(target, size, ref MemoryMarshal.GetArrayDataReference(data), usage);

        public static void BufferSubData<T>(BufferTarget target, IntPtr offset, IntPtr size, ref T data) where T : struct
        {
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
            => glTexImage2D(target, level, (int)internalFormat, width, height, border, format, type, (void*)pixels);

        public static void TexImage2D<T>(TextureTarget2d target, int level, TextureComponentCount internalFormat, int width, int height, int border, PixelFormat format, PixelType type, ref T pixels)
            where T : struct
        {
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref pixels))
                glTexImage2D(target, level, (int)internalFormat, width, height, border, format, type, pointer);
        }

        public static void TexSubImage2D(TextureTarget2d target, int level, int x, int y, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
            => glTexSubImage2D(target, level, x, y, width, height, format, type, (void*)pixels);

        public static void TexSubImage2D<T>(TextureTarget2d target, int level, int x, int y, int width, int height, PixelFormat format, PixelType type, ref T pixels) where T : struct
        {
            fixed (byte* pointer = &Unsafe.As<T, byte>(ref pixels))
                glTexSubImage2D(target, level, x, y, width, height, format, type, pointer);
        }

        public static void ReadPixels<T>(int x, int y, int width, int height, PixelFormat format, PixelType type, ref T pixels) where T : struct
        {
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
            fixed (Vector2* pointer = &value) glUniform2fv(location, 1, (float*)pointer);
        }

        public static void Uniform3(int location, ref Vector3 value)
        {
            fixed (Vector3* pointer = &value) glUniform3fv(location, 1, (float*)pointer);
        }

        public static void Uniform4(int location, ref Vector4 value)
        {
            fixed (Vector4* pointer = &value) glUniform4fv(location, 1, (float*)pointer);
        }

        public static void UniformMatrix2(int location, bool transpose, ref Matrix2 value)
        {
            fixed (Matrix2* pointer = &value) glUniformMatrix2fv(location, 1, toByte(transpose), (float*)pointer);
        }

        public static void UniformMatrix3(int location, bool transpose, ref Matrix3 value)
        {
            fixed (Matrix3* pointer = &value) glUniformMatrix3fv(location, 1, toByte(transpose), (float*)pointer);
        }

        public static void UniformMatrix4(int location, bool transpose, ref Matrix4 value)
        {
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

        public static void DeleteBuffer(int name) => glDeleteBuffers(1, &name);
        public static void DeleteFramebuffer(int name) => glDeleteFramebuffers(1, &name);
        public static void DeleteRenderbuffer(int name) => glDeleteRenderbuffers(1, &name);
        public static void DeleteVertexArray(int name) => glDeleteVertexArrays(1, &name);

        public static void DeleteTextures(int count, int[] names)
        {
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
