using System.Web.Mvc;
using System.Web.Routing;

namespace FitLife360.Web
{
    public static class RouteConfig
    {
        public static void RegisterRoutes(RouteCollection routes)
        {
            routes.IgnoreRoute("{resource}.axd/{*pathInfo}");
            routes.LowercaseUrls = true;

            routes.MapRoute(
                name: "Default",
                url: "{controller}/{action}/{id}",
                defaults: new { controller = "Home", action = "Index", id = UrlParameter.Optional },
                namespaces: new[] { "FitLife360.Web.Controllers" });

            // Addresses that fit no route, such as /a/b/c/d, get the site's own "not found" page.
            routes.MapRoute(
                name: "NotFound",
                url: "{*address}",
                defaults: new { controller = "Error", action = "Index" },
                namespaces: new[] { "FitLife360.Web.Controllers" });
        }
    }
}
