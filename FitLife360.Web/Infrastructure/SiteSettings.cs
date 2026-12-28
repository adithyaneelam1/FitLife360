using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using FitLife360.Services.Accounts;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>Settings of the whole site, read once from Web.config.</summary>
    public static class SiteSettings
    {
        /// <summary>Off for local HTTP; Web.Release.config switches it on.</summary>
        public static readonly bool RequireHttps = string.Equals(Setting("Site.RequireHttps"), "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>Addresses of our own reverse proxies. Only their X-Forwarded headers are believed.</summary>
        public static readonly ISet<string> Proxies = new HashSet<string>(
            (Setting("Site.ProxyAddresses") ?? string.Empty).Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(a => ClientConnection.Normalize(a, false)));

        public static readonly AttemptLimiter Attempts = new AttemptLimiter(AttemptLimits.Read(Setting));

        private static string Setting(string key) => ConfigurationManager.AppSettings[key];
    }
}
