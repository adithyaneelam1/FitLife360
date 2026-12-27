using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Hosting;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Data.Identity;
using FitLife360.Services.Setup;
using FitLife360.Web.Models;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.Owin;
using Microsoft.Owin.Security;

namespace FitLife360.Web.Controllers
{
    /// <summary>
    /// One-time creation of the first Admin account (/setup).
    ///
    /// Available only while no Admin exists AND setup has never completed. The operator proves
    /// server access with the random token written to App_Data\admin-setup-token.txt, and chooses
    /// the password in the form: nothing is hard-coded or stored in configuration. After success
    /// the token is deleted, a completion marker is written, and this controller returns 404.
    /// </summary>
    [AllowAnonymous]
    [OutputCache(NoStore = true, Duration = 0, Location = System.Web.UI.OutputCacheLocation.None)]
    public class SetupController : Controller
    {
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

        private ApplicationUserManager UserManager =>
            HttpContext.GetOwinContext().GetUserManager<ApplicationUserManager>();

        private ApplicationSignInManager SignInManager =>
            HttpContext.GetOwinContext().Get<ApplicationSignInManager>();

        private static AdminSetupTokenStore TokenStore =>
            new AdminSetupTokenStore(HostingEnvironment.MapPath("~/App_Data"));

        public const string SignedInNoticeKey = "SetupSignedInNotice";

        private IAuthenticationManager AuthenticationManager => HttpContext.GetOwinContext().Authentication;

        /// <summary>
        /// Runs before every other filter (including anti-forgery validation):
        /// 1. Once setup is closed, every request gets the same plain 404.
        /// 2. The setup form is only ever rendered for a SIGNED-OUT browser, so its anti-forgery
        ///    token belongs to the anonymous identity. If the browser has signed in since (e.g. by
        ///    registering in another tab), that token can never validate. Such a POST is not
        ///    processed at all: the operator is sent to the "sign out to continue" page instead of
        ///    hitting a server error. Anti-forgery validation itself stays fully in force.
        /// </summary>
        protected override void OnAuthorization(AuthorizationContext filterContext)
        {
            var db = HttpContext.GetOwinContext().Get<FitLife360DbContext>();
            if (TokenStore.IsCompleted || new AdminSetupService(db).IsAdminConfigured())
            {
                filterContext.Result = HttpNotFound();
                return;
            }

            var isSetupSubmission = string.Equals(Request.HttpMethod, "POST", System.StringComparison.OrdinalIgnoreCase)
                                    && filterContext.ActionDescriptor.ActionName == nameof(Index);
            if (isSetupSubmission && Request.IsAuthenticated)
            {
                TempData[SignedInNoticeKey] = "You signed in after opening the setup page, so that form can no longer be submitted. Nothing was created.";
                filterContext.Result = RedirectToAction(nameof(Index));
                return;
            }

            base.OnAuthorization(filterContext);
        }

        // GET: /setup
        public ActionResult Index()
        {
            if (Request.IsAuthenticated)
            {
                // The first Admin must be created from a signed-out browser (see OnAuthorization).
                ViewBag.SignedInAs = User.Identity.Name;
                return View("SignOutRequired");
            }

            TokenStore.EnsureToken();
            return View(new AdminSetupViewModel());
        }

        // POST: /setup/signout — signs the current account out and returns to the setup form.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult SignOut()
        {
            AuthenticationManager.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
            return RedirectToAction(nameof(Index));
        }

        // POST: /setup
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Index(AdminSetupViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Serialize submissions so two concurrent requests cannot both create an Admin.
            await Gate.WaitAsync();
            try
            {
                // Re-check inside the gate: another request may have just completed setup.
                if (await IsSetupClosedAsync())
                {
                    return HttpNotFound();
                }

                var tokenStore = TokenStore;
                if (!tokenStore.Validate(model.SetupToken))
                {
                    ModelState.AddModelError(nameof(model.SetupToken),
                        "The setup token is invalid or has expired. Reload this page to issue a new token if needed.");
                    return View(model);
                }

                var user = new ApplicationUser
                {
                    UserName = model.Email.Trim(),
                    Email = model.Email.Trim(),
                    EmailConfirmed = true,
                    FirstName = model.FirstName.Trim(),
                    LastName = model.LastName.Trim()
                };

                var result = await UserManager.CreateAsync(user, model.Password);
                if (result.Succeeded)
                {
                    result = await UserManager.AddToRoleAsync(user.Id, RoleNames.Admin);
                    if (!result.Succeeded)
                    {
                        await UserManager.DeleteAsync(user);
                    }
                }

                if (!result.Succeeded)
                {
                    foreach (var error in result.Errors)
                    {
                        ModelState.AddModelError(string.Empty, error);
                    }

                    return View(model);
                }

                tokenStore.Complete();

                await SignInManager.SignInAsync(user, isPersistent: false, rememberBrowser: false);
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
            }
            finally
            {
                Gate.Release();
            }
        }

        private async Task<bool> IsSetupClosedAsync()
        {
            if (TokenStore.IsCompleted)
            {
                return true;
            }

            var db = HttpContext.GetOwinContext().Get<FitLife360DbContext>();
            return await new AdminSetupService(db).IsAdminConfiguredAsync();
        }
    }
}
