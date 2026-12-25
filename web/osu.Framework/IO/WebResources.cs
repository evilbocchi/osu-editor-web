using System;
using System.Reflection;
using System.Runtime.InteropServices.JavaScript;

namespace osu.Framework.IO.Stores
{
    /// <summary>
    /// Files which tools/Packager has moved out of assemblies, to neither delay startup nor permanently take up memory.
    /// They're read from the browser's storage, or fetched on demand if not downloaded yet.
    /// </summary>
    public static partial class WebResources
    {
        private const string module = "osu-web";

        [JSImport("resources.size", module)]
        private static partial int getSize(string name);

        [JSImport("resources.read", module)]
        private static partial void read(string name, [JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

        [JSImport("resources.list", module)]
        private static partial string[] list(string prefix);

        public static bool Exists(string name) => OperatingSystem.IsBrowser() && getSize(name) >= 0;

        public static byte[]? Get(string name)
        {
            if (!OperatingSystem.IsBrowser())
                return null;

            int size = getSize(name);
            if (size < 0)
                return null;

            byte[] data = new byte[size];
            if (size > 0)
                read(name, data);
            return data;
        }

        /// <summary>Lists all files beginning with a prefix, which is not included in the results.</summary>
        public static string[] List(string prefix) => OperatingSystem.IsBrowser() ? list(prefix) : [];

        /// <summary>
        /// Makes translations available, which .NET would otherwise only load for the language chosen on startup.
        /// </summary>
        public static void RegisterSatelliteAssemblies() => AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            var name = new AssemblyName(args.Name);
            return string.IsNullOrEmpty(name.CultureName) || Get($"satellites/{name.CultureName}/{name.Name}.dll") is not byte[] data ? null : Assembly.Load(data);
        };
    }
}
