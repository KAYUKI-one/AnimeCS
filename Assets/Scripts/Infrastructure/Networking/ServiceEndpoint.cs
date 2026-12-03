using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace AnimeCS.Networking
{
    internal static class ServiceEndpoint
    {
        internal static bool AllowPrivateHttp(bool configured = false) => ReadFlag("ANIMECS_ALLOW_PRIVATE_HTTP", configured);
        internal static bool AllowDirectHttp(bool configured = false) => ReadFlag("ANIMECS_ALLOW_DIRECT_HTTP", configured);

        private static bool ReadFlag(string variable, bool configured)
        {
            string setting = Environment.GetEnvironmentVariable(variable);
            return setting == null ? configured : setting == "1" || string.Equals(setting,"true",StringComparison.OrdinalIgnoreCase);
        }

        internal static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(30);

        internal static HttpClientHandler Handler() => new DirectHttpHandler();

        private sealed class DirectHttpHandler : HttpClientHandler
        {
            private const int ConnectionLimit = 12;
            private readonly bool useServicePoint;

            internal DirectHttpHandler()
            {
                UseProxy = false;
                AllowAutoRedirect = false;
                try { MaxConnectionsPerServer = ConnectionLimit; }
                // Unity's MonoWebRequestHandler exposes this property but throws from its setter.
                catch (NotImplementedException) { useServicePoint = true; }
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                if (useServicePoint)
                    ServicePointManager.FindServicePoint(request.RequestUri, null).ConnectionLimit = ConnectionLimit;
                return base.SendAsync(request, cancel);
            }
        }

        internal static string Resolve(string url, int defaultPort, bool allowPrivateHttp) =>
            Resolve(url, defaultPort, allowPrivateHttp, false);

        internal static string Resolve(string url, int defaultPort, bool allowPrivateHttp, bool allowDirectHttp)
        {
            if (string.IsNullOrEmpty(url)) return "http://127.0.0.1:" + defaultPort;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new ArgumentException("服务地址无效");
            if (uri.Scheme == Uri.UriSchemeHttp && !PermitsHttp(uri, allowPrivateHttp, allowDirectHttp))
                throw new ArgumentException(allowDirectHttp ? "HTTP 直连需要 IP 地址和显式非默认端口。" :
                    "远程服务需要 HTTPS。可信私有局域网可显式启用 HTTP 并填写私有 IP 地址。");
            return uri.AbsoluteUri.TrimEnd('/');
        }

        private static bool PermitsHttp(Uri uri, bool allowPrivateHttp, bool allowDirectHttp)
        {
            if (uri.IdnHost.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
            if (!IPAddress.TryParse(uri.DnsSafeHost, out var ip)) return false;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (IPAddress.IsLoopback(ip)) return true;
            // Uri canonicalizes abbreviated and integer IPv4 hosts. Direct IPv4 must be written in dotted notation.
            if (allowDirectHttp && !uri.IsDefaultPort && uri.Port > 0 &&
                (uri.HostNameType == UriHostNameType.IPv6 ||
                 uri.OriginalString.StartsWith("http://" + uri.Host + ":", StringComparison.OrdinalIgnoreCase)))
                return true;
            if (!allowPrivateHttp) return false;
            byte[] bytes = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetworkV6) return (bytes[0] & 0xfe) == 0xfc;
            return bytes[0] == 10 || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31 ||
                bytes[0] == 192 && bytes[1] == 168;
        }
    }
}
