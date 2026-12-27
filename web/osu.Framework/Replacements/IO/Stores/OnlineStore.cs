// Replaces upstream's store, which waits for requests to complete. Here, only what has been downloaded beforehand can be returned.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace osu.Framework.IO.Stores
{
    public class OnlineStore : IResourceStore<byte[]>
    {
        public async Task<byte[]> GetAsync(string url, CancellationToken cancellationToken = default)
        {
            if (!validateScheme(url))
                return null!;

            await OnlineContent.Prepare(GetLookupUrl(url)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return Get(url);
        }

        public virtual byte[] Get(string url) => validateScheme(url) ? OnlineContent.Get(GetLookupUrl(url))! : null!;

        public Stream GetStream(string url) => Get(url) is byte[] data ? new MemoryStream(data) : null!;

        public IEnumerable<string> GetAvailableResources() => Enumerable.Empty<string>();

        /// <summary>
        /// Returns the URL used to look up the requested resource.
        /// </summary>
        /// <param name="url">The original URL for lookup.</param>
        protected virtual string GetLookupUrl(string url) => url;

        private static bool validateScheme(string url)
            => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        public void Dispose()
        {
        }
    }
}
