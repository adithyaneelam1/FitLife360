using System.Web;
using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Turns text that ASP.NET refuses as possible HTML (for example "&lt;b&gt;") into a clear 400 page
    /// instead of a server error. The request is still refused.
    /// </summary>
    public sealed class RequestValidationErrorAttribute : FilterAttribute, IExceptionFilter
    {
        public const string ViewName = "~/Views/Shared/RequestValidationError.cshtml";

        public RequestValidationErrorAttribute()
        {
            Order = 1; // before the global HandleErrorAttribute, like AntiForgeryErrorAttribute
        }

        public void OnException(ExceptionContext filterContext)
        {
            if (filterContext == null || filterContext.ExceptionHandled || !(filterContext.Exception is HttpRequestValidationException))
            {
                return;
            }

            var response = filterContext.HttpContext.Response;
            response.StatusCode = 400;
            response.TrySkipIisCustomErrors = true;
            filterContext.Result = new ViewResult { ViewName = ViewName };
            filterContext.ExceptionHandled = true;
        }
    }
}
