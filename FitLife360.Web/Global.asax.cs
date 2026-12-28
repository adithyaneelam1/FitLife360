using System.Data.Entity;
using System.Security.Claims;
using System.Web;
using System.Web.Helpers;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;
using FitLife360.Data;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web
{
    public class MvcApplication : HttpApplication
    {
        protected void Application_Start()
        {
            ErrorLog.Current = new ErrorLog(Server.MapPath("~/App_Data/errors.log"));

            // Schema is managed exclusively by EF6 Code First Migrations (Update-Database),
            // never created or altered implicitly at runtime.
            Database.SetInitializer<FitLife360DbContext>(null);

            MvcHandler.DisableMvcResponseHeader = true;
            AntiForgeryConfig.UniqueClaimTypeIdentifier = ClaimTypes.NameIdentifier;

            // App-specific cookie name: browsers share localhost cookies across ports, so other local
            // apps using the default "__RequestVerificationToken" cookie would overwrite ours.
            AntiForgeryConfig.CookieName = "FitLife360.Antiforgery";

            ViewEngines.Engines.Clear();
            ViewEngines.Engines.Add(new RazorViewEngine());

            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            BundleConfig.RegisterBundles(BundleTable.Bundles);
            AiConfig.StartLog(Server.MapPath("~/App_Data/ai.log"));
        }

        /// <summary>In production every page needs HTTPS. Local HTTP development has the setting off.</summary>
        protected void Application_BeginRequest()
        {
            var context = new HttpContextWrapper(Context);
            if (!SiteSettings.RequireHttps || ClientConnection.IsHttps(context.Request))
            {
                return;
            }

            if (Request.HttpMethod == "GET" || Request.HttpMethod == "HEAD")
            {
                Response.RedirectPermanent("https://" + Request.Url.Host + Request.RawUrl, false);
            }
            else
            {
                SiteErrors.ShowFile(context, 403); // what was sent, such as a password, has already travelled unprotected
            }

            CompleteRequest();
        }

        protected void Application_Error() => SiteErrors.Handle(this);
    }
}
