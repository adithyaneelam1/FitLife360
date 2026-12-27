using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>A 404 that shows the site's own page instead of the bare web-server error.</summary>
    public sealed class NotFoundPageResult : HttpNotFoundResult
    {
        public const string ViewName = "~/Views/Shared/NotFound.cshtml";

        public override void ExecuteResult(ControllerContext context)
        {
            var response = context.HttpContext.Response;
            response.StatusCode = StatusCode;
            response.TrySkipIisCustomErrors = true;
            new ViewResult { ViewName = ViewName }.ExecuteResult(context);
        }
    }
}
