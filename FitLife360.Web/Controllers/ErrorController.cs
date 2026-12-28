using System.Web.Mvc;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Controllers
{
    /// <summary>The page for an unknown address, and for the errors that <see cref="SiteErrors"/> passes on.</summary>
    [AllowAnonymous]
    public class ErrorController : Controller
    {
        public ActionResult Index()
        {
            var status = HttpContext.Items[SiteErrors.StatusKey] as int? ?? 404;
            Response.StatusCode = status;
            Response.TrySkipIisCustomErrors = true;
            return View(status == 404 ? "NotFound" : status == 500 ? "Error" : "BadRequest");
        }
    }
}
