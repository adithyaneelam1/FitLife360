using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using FitLife360.Core.Common;
using FitLife360.Core.Security;
using FitLife360.Data;
using Microsoft.AspNet.Identity.Owin;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Shared plumbing for controllers: the per-request DbContext, the current Actor, mapping service
    /// results to MVC results and flash messages. Business rules stay in Services.
    /// </summary>
    [RequestValidationError]
    public abstract class AppControllerBase : Controller
    {
        public const string SuccessMessageKey = "AdminSuccess";
        public const string ErrorMessageKey = "AdminError";
        public const string InfoMessageKey = "AdminInfo";

        protected FitLife360DbContext Db => HttpContext.GetOwinContext().Get<FitLife360DbContext>();

        protected Actor CurrentActor => User.ToActor();

        protected void FlashSuccess(string message) => TempData[SuccessMessageKey] = message;

        protected void FlashError(string message) => TempData[ErrorMessageKey] = message;

        protected void FlashInfo(string message) => TempData[InfoMessageKey] = message;

        /// <summary>
        /// Copies service errors into ModelState, attaching each to a field when its text names one
        /// (first matching hint wins), otherwise to the form as a whole.
        /// </summary>
        protected void AddErrors(OperationResult result, IEnumerable<KeyValuePair<string, string>> fieldHints = null)
        {
            var hints = (fieldHints ?? Enumerable.Empty<KeyValuePair<string, string>>()).ToList();
            foreach (var error in result.Errors)
            {
                var field = hints.FirstOrDefault(h => error.IndexOf(h.Key, StringComparison.OrdinalIgnoreCase) >= 0).Value ?? string.Empty;
                ModelState.AddModelError(field, error);
            }
        }

        protected override HttpNotFoundResult HttpNotFound(string statusDescription) => new NotFoundPageResult();

        /// <summary>Not found → 404; forbidden → 403 page; anything else → null (caller re-shows the form).</summary>
        protected ActionResult ResultForFailure(OperationResult result)
        {
            switch (result.ErrorKind)
            {
                case OperationErrorKind.NotFound:
                    return HttpNotFound();
                case OperationErrorKind.Forbidden:
                    return Forbidden();
                default:
                    return null;
            }
        }

        /// <summary>For one-button actions: 404/403 when that is the answer, otherwise a message and a redirect.</summary>
        protected ActionResult Finish(OperationResult result, string success, ActionResult next)
        {
            if (result.Succeeded)
            {
                FlashSuccess(success);
                return next;
            }

            var failure = ResultForFailure(result);
            if (failure == null)
            {
                FlashError(string.Join(" ", result.Errors));
            }

            return failure ?? next;
        }

        protected ActionResult Forbidden()
        {
            Response.StatusCode = 403;
            Response.TrySkipIisCustomErrors = true;
            return View("~/Views/Shared/AccessDenied.cshtml");
        }
    }
}
