using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using osu.Framework.Graphics;

namespace osu.Framework.IO.Stores
{
    /// <summary>
    /// A component which gets a file from an <see cref="OnlineStore"/> as part of loading.
    /// </summary>
    public interface IHasOnlineContent
    {
        /// <summary>The address of the file, or nothing if there is none.</summary>
        string? OnlineContentUrl { get; }
    }

    /// <summary>
    /// Files from the internet. As nothing can wait for them while loading, they're downloaded before that begins.
    /// Implemented by <c>src/OsuEditorWeb/wwwroot/js/mirrors.js</c>, which also decides what may be downloaded.
    /// </summary>
    public static partial class OnlineContent
    {
        private const string module = "osu-web";

        [JSImport("mirrors.load", module)]
        [return: JSMarshalAs<JSType.Promise<JSType.Boolean>>]
        private static partial Task<bool> load(string url);

        [JSImport("mirrors.size", module)]
        private static partial int getSize(string url);

        [JSImport("mirrors.read", module)]
        private static partial void read(string url, [JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

        /// <summary>Downloads what is needed to load some components.</summary>
        /// <returns>Nothing if they can be loaded right away.</returns>
        internal static Task? Prepare(IEnumerable<Drawable> components)
        {
            List<Task>? downloads = null;

            foreach (var component in components)
            {
                if (component is IHasOnlineContent { OnlineContentUrl: { Length: > 0 } url })
                    (downloads ??= new List<Task>()).Add(Prepare(url));
            }

            return downloads == null ? null : Task.WhenAll(downloads);
        }

        /// <summary>Downloads a file, for <see cref="Get"/> to return.</summary>
        public static Task Prepare(string url) => OperatingSystem.IsBrowser() ? load(url) : Task.CompletedTask;

        /// <returns>The contents of a file, or nothing if it hasn't been downloaded or doesn't exist.</returns>
        public static byte[]? Get(string url)
        {
            int size = OperatingSystem.IsBrowser() ? getSize(url) : -1;
            if (size < 0)
                return null;

            byte[] data = new byte[size];
            if (size > 0)
                read(url, data);
            return data;
        }
    }
}
