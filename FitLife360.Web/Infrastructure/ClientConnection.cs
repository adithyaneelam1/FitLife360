using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Web;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// The visitor's address and whether they use HTTPS. The X-Forwarded headers count only when the
    /// request comes from a configured proxy: anybody else could write them to get around the limits.
    /// </summary>
    public static class ClientConnection
    {
        public static string Address(HttpRequestBase request) => Address(request.UserHostAddress, request.Headers["X-Forwarded-For"], SiteSettings.Proxies);

        public static bool IsHttps(HttpRequestBase request) =>
            request.IsSecureConnection || (SiteSettings.Proxies.Contains(Normalize(request.UserHostAddress, false))
                && string.Equals(request.Headers["X-Forwarded-Proto"], "https", StringComparison.OrdinalIgnoreCase));

        public static string Address(string peer, string forwardedFor, ISet<string> proxies)
        {
            if (proxies.Contains(Normalize(peer, false)))
            {
                // Each proxy adds the address it saw at the end; what the visitor sent stays in front.
                var visitor = (forwardedFor ?? string.Empty).Split(',').Select(a => a.Trim()).LastOrDefault(a => a.Length > 0 && !proxies.Contains(Normalize(a, false)));
                peer = visitor ?? peer;
            }

            return Normalize(peer, true);
        }

        /// <param name="network">For IPv6 only the first 64 bits: one connection can use all the others.</param>
        public static string Normalize(string address, bool network)
        {
            address = (address ?? string.Empty).Trim();
            var colon = address.LastIndexOf(':');
            if (colon > 0 && address.IndexOf(':') == colon)
            {
                address = address.Substring(0, colon); // IPv4 with a port
            }

            if (!IPAddress.TryParse(address, out var ip))
            {
                return "unknown";
            }

            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }

            if (ip.AddressFamily != AddressFamily.InterNetworkV6 || !network)
            {
                return new IPAddress(ip.GetAddressBytes()).ToString();
            }

            return new IPAddress(ip.GetAddressBytes().Take(8).Concat(new byte[8]).ToArray()) + "/64";
        }
    }
}
