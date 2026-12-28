using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Security;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Remembers that this browser signed in to an account before. It gives no access: wrong passwords
    /// from it are only counted apart, so strangers' attempts can't keep the owner out.
    /// </summary>
    public static class DeviceCookie
    {
        private const string Name = "FitLife360.Device";
        private const string Purpose = "FitLife360 known device";
        private const int Days = 180;

        public static void Issue(HttpContextBase context, string userId)
        {
            var expires = DateTime.UtcNow.AddDays(Days);
            context.Response.Cookies.Set(new HttpCookie(Name, Protect(userId, Guid.NewGuid().ToString("N"), expires))
            {
                HttpOnly = true,
                Secure = SiteSettings.RequireHttps || context.Request.IsSecureConnection,
                SameSite = SameSiteMode.Lax,
                Expires = expires
            });
        }

        /// <summary>The browser's id, or null when it is not known for this account.</summary>
        public static string Read(HttpContextBase context, string userId) => Unprotect(context.Request.Cookies[Name]?.Value, userId, DateTime.UtcNow);

        public static string Protect(string userId, string device, DateTime expires)
        {
            var text = userId + "|" + device + "|" + expires.Ticks.ToString(CultureInfo.InvariantCulture);
            return HttpServerUtility.UrlTokenEncode(MachineKey.Protect(Encoding.UTF8.GetBytes(text), Purpose));
        }

        public static string Unprotect(string value, string userId, DateTime utcNow)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(userId))
            {
                return null;
            }

            try
            {
                var bytes = HttpServerUtility.UrlTokenDecode(value);
                var parts = bytes == null ? new string[0] : Encoding.UTF8.GetString(MachineKey.Unprotect(bytes, Purpose)).Split('|');
                return parts.Length == 3 && parts[0] == userId && long.TryParse(parts[2], out var ticks) && ticks > utcNow.Ticks ? parts[1] : null;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException || ex is ArgumentException)
            {
                return null; // changed by hand, or made with an older key
            }
        }
    }
}
