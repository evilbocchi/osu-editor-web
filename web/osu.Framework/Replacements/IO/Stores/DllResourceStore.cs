// Replaces upstream's class of the same name, adding resources which have been moved out of their assembly (see WebResources).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Extensions;

namespace osu.Framework.IO.Stores
{
    public class DllResourceStore : IResourceStore<byte[]>
    {
        private readonly Assembly assembly;
        private readonly string prefix;

        public DllResourceStore(string dllName)
            : this(Assembly.Load(Path.GetFileNameWithoutExtension(dllName)))
        {
        }

        public DllResourceStore(AssemblyName name)
            : this(Assembly.Load(name))
        {
        }

        public DllResourceStore(Assembly assembly)
        {
            this.assembly = assembly;
            prefix = assembly.GetName().Name!;
        }

        public byte[] Get(string name)
        {
            this.LogIfNonBackgroundThread(name);

            string resource = getResourceName(name);

            if (WebResources.Get(resource) is byte[] data)
                return data;

            using (var input = assembly.GetManifestResourceStream(resource))
                return input?.ReadAllBytesToArray()!;
        }

        public virtual Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));

        public IEnumerable<string> GetAvailableResources()
        {
            foreach (string name in WebResources.List($"{prefix}.").Concat(assembly.GetManifestResourceNames().Select(n => n.StartsWith(prefix, StringComparison.Ordinal) ? n.Substring(prefix.Length + 1) : n)))
            {
                // Only the last dot is the one of a file extension, all others have been directory separators.
                int extension = Math.Max(0, name.LastIndexOf('.'));
                yield return string.Concat(name.Substring(0, extension).Replace('.', '/'), name.AsSpan(extension));
            }
        }

        public Stream GetStream(string name)
        {
            this.LogIfNonBackgroundThread(name);

            string resource = getResourceName(name);
            return WebResources.Get(resource) is byte[] data ? new MemoryStream(data, 0, data.Length, false, true) : assembly.GetManifestResourceStream(resource)!;
        }

        private string getResourceName(string name)
        {
            string[] split = name.Split('/');
            for (int i = 0; i < split.Length - 1; i++)
                split[i] = split[i].Replace('-', '_');

            return $@"{prefix}.{string.Join('.', split)}";
        }

        public void Dispose()
        {
        }
    }
}
