// Mirrors are contacted by JavaScript instead, so nothing should ever be requested here. As these are closer to upstream's WebRequest than
// those of .NET with the same names, it uses them to send requests. This not only avoids relying on types which aren't supported in
// browsers, but also guarantees that anything not disabled elsewhere fails without contacting any server.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace osu.Framework.IO.Network
{
    internal class SocketsHttpHandler : HttpMessageHandler
    {
        public DecompressionMethods AutomaticDecompression { get; set; }
        public ICredentials? DefaultProxyCredentials { get; set; }
        public Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? ConnectCallback { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(new HttpRequestException("Online features are not available."));
    }

    internal class Socket : IDisposable
    {
        public static bool OSSupportsIPv6 => false;

        public bool NoDelay { get; set; }

        public Socket(AddressFamily addressFamily, SocketType socketType, ProtocolType protocolType)
        {
        }

        public ValueTask ConnectAsync(EndPoint endPoint, CancellationToken cancellationToken) => throw new PlatformNotSupportedException();

        public void Dispose()
        {
        }
    }

    internal class NetworkStream : MemoryStream
    {
        public NetworkStream(Socket socket, bool ownsSocket)
        {
        }
    }
}
