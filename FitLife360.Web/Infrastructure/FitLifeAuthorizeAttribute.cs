using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Like [Authorize], but a signed-in user who lacks the required role gets a 403
    /// "Access denied" page instead of being bounced back to the login page.
    /// </summary>
    public class FitLifeAuthorizeAttribute : AuthorizeAttribute
    {
        protected override void HandleUnauthorizedRequest(AuthorizationContext filterContext)
        {
            var httpContext = filterContext.HttpContext;
            if (httpContext.User != null && httpContext.User.Identity.IsAuthenticated)
            {
                httpContext.Response.StatusCode = 403;
                httpContext.Response.TrySkipIisCustomErrors = true;
                filterContext.Result = new ViewResult { ViewName = "~/Views/Shared/AccessDenied.cshtml" };
                return;
            }

            base.HandleUnauthorizedRequest(filterContext);
        }
    }
}
