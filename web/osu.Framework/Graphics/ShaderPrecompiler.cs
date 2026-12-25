using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Extensions;
using osu.Framework.Graphics.OpenGL;
using osu.Framework.Graphics.OpenGL.Shaders;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osuTK.Graphics.ES30;
using Veldrid.SPIRV;

namespace osu.Framework.Graphics.Web
{
    /// <summary>
    /// Fills upstream's shader cache at build time, as its cross-compiler is a native library not available in browsers.
    /// </summary>
    /// <remarks>
    /// Upstream only decides at runtime which vertex and fragment shaders to combine, so all combinations which are valid get compiled.
    /// </remarks>
    public static class ShaderPrecompiler
    {
        /// <returns>The amount of shaders compiled, and the names of those which can't be combined with any other.</returns>
        public static (int count, string[] unusable) Run(IResourceStore<byte[]> resources, string outputDirectory)
        {
            var renderer = new GLRenderer();
            var store = new ShaderManager(renderer, new NamespacedResourceStore<byte[]>(resources, @"Shaders"));
            var cache = new ShaderCompilationStore { CacheStorage = new NativeStorage(outputDirectory) };

            var vertexParts = load(".vs", ShaderType.VertexShader);
            var fragmentParts = load(".fs", ShaderType.FragmentShader);
            var unusable = vertexParts.Concat(fragmentParts).Select(p => p.Name).ToHashSet();
            int count = 0;

            Parallel.ForEach(vertexParts.SelectMany(v => fragmentParts.Select(f => (vertex: v, fragment: f))), pair =>
            {
                try
                {
                    cache.CompileVertexFragment(pair.vertex.GetRawText(), pair.fragment.GetRawText(), CrossCompileTarget.ESSL);
                }
                catch (Exception)
                {
                    // Expected if the fragment shader takes inputs which the vertex shader doesn't provide.
                    return;
                }

                lock (unusable)
                {
                    unusable.Remove(pair.vertex.Name);
                    unusable.Remove(pair.fragment.Name);
                    count++;
                }
            });

            foreach (string file in Directory.GetFiles(outputDirectory))
                removeIntermediates(file);

            return (count, unusable.ToArray());

            List<GLShaderPart> load(string extension, ShaderType type)
                => resources.GetAvailableResources()
                            .Where(n => n.StartsWith(@"Shaders/", StringComparison.Ordinal) && Path.GetExtension(n) == extension)
                            .Select(n => n.Substring(@"Shaders/".Length))
                            .Distinct()
                            .Order()
                            .Select(name => new GLShaderPart(renderer, name, store.GetRawData(name), type, store))
                            .ToList();
        }

        /// <summary>The bytecode which shaders are translated from makes up most of the cache, but isn't used by OpenGL.</summary>
        private static void removeIntermediates(string file)
        {
            string data;

            using (var reader = new BinaryReader(File.OpenRead(file)))
            {
                reader.ReadString();
                data = reader.ReadString();
            }

            var compilation = JsonConvert.DeserializeObject<VertexFragmentShaderCompilation>(data)!;
            compilation.VertexBytes = [];
            compilation.FragmentBytes = [];
            data = JsonConvert.SerializeObject(compilation);

            using (var writer = new BinaryWriter(File.Create(file)))
            {
                writer.Write(data.ComputeMD5Hash());
                writer.Write(data);
            }
        }
    }

    /// <summary>
    /// Upstream's cache of compiled shaders, preferring the ones which come with the build.
    /// </summary>
    internal class PrecompiledShaderStorage : NativeStorage
    {
        // This signature is what upstream creates storages for subdirectories with.
        public PrecompiledShaderStorage(string path, GameHost? host = null)
            : base(path, host)
        {
        }

        private static string resourceName(string path) => $"shaders/{path}";

        public override bool Exists(string path) => WebResources.Exists(resourceName(path)) || base.Exists(path);

        public override Stream? GetStream(string path, FileAccess access = FileAccess.Read, FileMode mode = FileMode.OpenOrCreate)
        {
            if (access == FileAccess.Read && WebResources.Get(resourceName(path)) is byte[] data)
                return new MemoryStream(data);

            return base.GetStream(path, access, mode);
        }
    }

    internal class WebCacheStorage : NativeStorage
    {
        // This signature is what upstream creates storages for subdirectories with.
        public WebCacheStorage(string path, GameHost? host = null)
            : base(path, host)
        {
        }

        public override Storage GetStorageForDirectory(string path) => path == "shaders" ? new PrecompiledShaderStorage(GetFullPath(path, true)) : base.GetStorageForDirectory(path);
    }
}
