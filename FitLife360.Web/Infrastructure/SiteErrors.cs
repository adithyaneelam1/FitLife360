using System;
using System.IO;
using System.Web;
using System.Web.Management;
using System.Web.Mvc;
using System.Web.Routing;
using FitLife360.Web.Controllers;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>Decides for every unhandled error what is logged and which page the visitor sees.</summary>
    public static class SiteErrors
    {
        public const string StatusKey = "FitLife360.ErrorStatus";

        /// <summary>400 to 499 for a request that can't be answered; 500 for a fault of the site.</summary>
        public static int StatusOf(Exception error)
        {
            if (error is HttpRequestValidationException)
            {
                return 400;
            }

            // MVC: the address has no usable value for a number, such as /weight/edit/abc.
            if (error is ArgumentException && error.TargetSite?.DeclaringType == typeof(ActionDescriptor))
            {
                return 404;
            }

            if (error is HttpException http)
            {
                var status = http.WebEventCode == WebEventCodes.RuntimeErrorPostTooLarge ? 413 : http.GetHttpCode();
                return status >= 400 && status < 500 ? status : 500;
            }

            return 500;
        }

        /// <summary>For Application_Error: everything that no filter has handled.</summary>
        public static void Handle(HttpApplication application)
        {
            var context = new HttpContextWrapper(application.Context);
            var error = application.Server.GetLastError();
            if (error == null)
            {
                return;
            }

            // ASP.NET wraps errors of pages and handlers.
            if (error is HttpUnhandledException && error.InnerException != null)
            {
                error = error.InnerException;
            }

            var status = StatusOf(error);
            if (status == 500)
            {
                if (error is HttpException && !context.Response.IsClientConnected)
                {
                    return; // the visitor left
                }

                ErrorLog.Current?.Write(error, context);
                if (!application.Context.IsCustomErrorEnabled)
                {
                    return; // developers on this computer see the details
                }
            }

            if (context.Response.HeadersWritten)
            {
                return;
            }

            application.Server.ClearError();
            Show(context, status);
        }

        private static void Show(HttpContextBase context, int status)
        {
            context.Items[StatusKey] = status;
            try
            {
                Reset(context.Response, status);
                var route = new RouteData();
                route.Values["controller"] = "Error";
                route.Values["action"] = "Index";
                ((IController)new ErrorController()).Execute(new RequestContext(context, route));
            }
            catch (Exception ex)
            {
                // The page itself failed, for example because the layout has a fault: a plain file needs nothing.
                ErrorLog.Current?.Write(ex, context);
                ShowFile(context, status);
            }
        }

        public static void ShowFile(HttpContextBase context, int status)
        {
            Reset(context.Response, status);
            context.Response.Write(File.ReadAllText(context.Server.MapPath(status == 500 ? "~/ErrorPages/500.html" : "~/ErrorPages/404.html")));
        }

        private static void Reset(HttpResponseBase response, int status)
        {
            response.Clear();
            response.StatusCode = status;
            response.TrySkipIisCustomErrors = true;
            response.ContentType = "text/html"; // an error before the page started leaves none, and browsers then show the source
            response.Charset = "utf-8";
            response.Cache.SetCacheability(HttpCacheability.NoCache);
            response.Cache.SetNoStore();
        }
    }

    /// <summary>Logs errors of controllers and views, then shows the error page like its base class.</summary>
    public sealed class LogErrorsAttribute : HandleErrorAttribute
    {
        public override void OnException(ExceptionContext filterContext)
        {
            // Bad requests go on to Application_Error, which has a page for each status.
            if (filterContext == null || filterContext.ExceptionHandled || SiteErrors.StatusOf(filterContext.Exception) != 500)
            {
                return;
            }

            ErrorLog.Current?.Write(filterContext.Exception, filterContext.HttpContext);
            base.OnException(filterContext);
        }
    }
}
