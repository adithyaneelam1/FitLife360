using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Turns a REJECTED anti-forgery token into a clear 400 page instead of a server error.
    /// The request is still refused (nothing it asked for happens); validation is unchanged.
    /// Typical causes: the form was opened before signing in/out, or it expired.
    /// Order = 1 so it runs before the global HandleErrorAttribute (exception filters run in
    /// reverse order).
    /// </summary>
    public sealed class AntiForgeryErrorAttribute : FilterAttribute, IExceptionFilter
    {
        public const string ViewName = "~/Views/Shared/AntiForgeryError.cshtml";

        public AntiForgeryErrorAttribute()
        {
            Order = 1;
        }

        public void OnException(ExceptionContext filterContext)
        {
            if (filterContext == null || filterContext.ExceptionHandled || !(filterContext.Exception is HttpAntiForgeryException))
            {
                return;
            }

            var response = filterContext.HttpContext.Response;
            response.StatusCode = 400;
            response.TrySkipIisCustomErrors = true;

            var viewData = new ViewDataDictionary();
            viewData["ReturnPath"] = filterContext.HttpContext.Request.RawUrl;
            filterContext.Result = new ViewResult { ViewName = ViewName, ViewData = viewData };
            filterContext.ExceptionHandled = true;
        }
    }
}
