using System;
using FitLife360.Data;
using FitLife360.Data.Identity;
using FitLife360.Web.Infrastructure;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.Owin;
using Microsoft.Owin;
using Microsoft.Owin.Host.SystemWeb;
using Microsoft.Owin.Security.Cookies;
using Owin;

namespace FitLife360.Web
{
    public partial class Startup
    {
        public void ConfigureAuth(IAppBuilder app)
        {
            // One DbContext / manager instance per request.
            app.CreatePerOwinContext(FitLife360DbContext.Create);
            app.CreatePerOwinContext<ApplicationUserManager>(ApplicationUserManager.Create);
            app.CreatePerOwinContext<ApplicationSignInManager>(ApplicationSignInManager.Create);
            app.CreatePerOwinContext<ApplicationRoleManager>(ApplicationRoleManager.Create);

            app.UseCookieAuthentication(new CookieAuthenticationOptions
            {
                AuthenticationType = DefaultAuthenticationTypes.ApplicationCookie,
                LoginPath = new PathString("/Account/Login"),
                CookieName = "FitLife360.Auth",
                CookieHttpOnly = true,
                CookieSecure = SiteSettings.RequireHttps ? CookieSecureOption.Always : CookieSecureOption.SameAsRequest,
                CookieSameSite = SameSiteMode.Lax,
                // Avoids the known OWIN/System.Web cookie-loss issue.
                CookieManager = new SystemWebCookieManager(),
                ExpireTimeSpan = TimeSpan.FromMinutes(60),
                SlidingExpiration = true,
                Provider = new CookieAuthenticationProvider
                {
                    // Re-reads the account once a minute: sessions end soon after a password reset, a lock,
                    // a deactivation or a removed role. Added roles arrive without logging in again, except Admin.
                    OnValidateIdentity = SecurityStampValidator.OnValidateIdentity<ApplicationUserManager, ApplicationUser>(
                        validateInterval: TimeSpan.FromMinutes(1),
                        regenerateIdentity: (manager, user) => user.GenerateUserIdentityAsync(manager))
                }
            });
        }
    }
}
