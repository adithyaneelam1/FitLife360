using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Data.Identity;
using FitLife360.Services.Accounts;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.Owin;
using Microsoft.Owin.Security;

namespace FitLife360.Web.Controllers
{
    [Authorize]
    public class AccountController : Controller
    {
        private ApplicationSignInManager SignInManager =>
            HttpContext.GetOwinContext().Get<ApplicationSignInManager>();

        private ApplicationUserManager UserManager =>
            HttpContext.GetOwinContext().GetUserManager<ApplicationUserManager>();

        private IAuthenticationManager AuthenticationManager =>
            HttpContext.GetOwinContext().Authentication;

        // GET: /Account/Login
        [AllowAnonymous]
        public ActionResult Login(string returnUrl)
        {
            // Already signed in: go home rather than to returnUrl, which avoids a redirect loop
            // when returnUrl points at a page this user is not authorized for.
            if (Request.IsAuthenticated)
            {
                return RedirectToAction("Index", "Home");
            }

            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        // POST: /Account/Login
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Login(LoginViewModel model, string returnUrl)
        {
            ViewBag.ReturnUrl = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // The account's id, because SQL Server treats several spellings of an address as the same one.
            var user = await UserManager.FindByNameAsync(model.Email);
            var attempt = SiteSettings.Attempts.SignIn(user?.Id ?? "none:" + model.Email.Trim().ToUpperInvariant(),
                ClientConnection.Address(Request), DeviceCookie.Read(HttpContext, user?.Id));
            if (!attempt.Allowed)
            {
                return TooManyAttempts(attempt, "sign-in", model);
            }

            // No lockout in the database: with it, anybody could keep another person's account locked.
            var result = await SignInManager.PasswordSignInAsync(model.Email, model.Password, model.RememberMe, shouldLockout: false);

            switch (result)
            {
                case SignInStatus.Success:
                    // Deactivated accounts are rejected only after a correct password,
                    // so account status is never disclosed to someone guessing.
                    if (user == null || !user.IsActive)
                    {
                        AuthenticationManager.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
                        ModelState.AddModelError(string.Empty, "This account has been deactivated. Please contact support.");
                        return View(model);
                    }

                    attempt.Succeeded();
                    DeviceCookie.Issue(HttpContext, user.Id);
                    return RedirectToLocal(returnUrl);

                case SignInStatus.LockedOut:
                    ModelState.AddModelError(string.Empty, "This account is locked. Please try again later, or contact support.");
                    return View(model);

                default:
                    ModelState.AddModelError(string.Empty, "Invalid email or password.");
                    return View(model);
            }
        }

        // GET: /Account/Register
        [AllowAnonymous]
        public ActionResult Register()
        {
            if (Request.IsAuthenticated)
            {
                return RedirectToAction("Index", "Home");
            }

            return View();
        }

        // POST: /Account/Register
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var attempt = SiteSettings.Attempts.SignUp(ClientConnection.Address(Request));
            if (!attempt.Allowed)
            {
                return TooManyAttempts(attempt, "sign-up", model);
            }

            var user = new ApplicationUser
            {
                UserName = model.Email.Trim(),
                Email = model.Email.Trim(),
                FirstName = model.FirstName.Trim(),
                LastName = model.LastName.Trim()
            };

            var result = await UserManager.CreateAsync(user, model.Password);
            if (result.Succeeded)
            {
                result = await UserManager.AddToRoleAsync(user.Id, RoleNames.Member);
            }

            if (result.Succeeded)
            {
                await SignInManager.SignInAsync(user, isPersistent: false, rememberBrowser: false);
                DeviceCookie.Issue(HttpContext, user.Id);
                return RedirectToAction("Index", "Home");
            }

            AddErrors(result);
            return View(model);
        }

        // GET: /Account/ResetPassword?userId=&code= (the link an Admin gives to the account's owner)
        [AllowAnonymous]
        [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
        public ActionResult ResetPassword(string userId, string code)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                return new NotFoundPageResult();
            }

            return View(new ResetPasswordViewModel { UserId = userId, Code = code });
        }

        // POST: /Account/ResetPassword
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var db = HttpContext.GetOwinContext().Get<FitLife360DbContext>();
            var result = await new UserAdminService(db, UserManager).ResetPasswordAsync(model.UserId, model.Code, model.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error);
                }

                return View(model);
            }

            // The owner can log in now, even while strangers have used up the attempts for this account.
            DeviceCookie.Issue(HttpContext, model.UserId);
            AuthenticationManager.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
            TempData[AppControllerBase.SuccessMessageKey] = "Your new password is saved. Log in with it now.";
            return RedirectToAction("Login");
        }

        // POST: /Account/LogOff
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LogOff()
        {
            var actor = User.ToActor();
            if (actor != null)
            {
                AiConfig.Conversations.ClearAll(actor.UserId);
            }

            AuthenticationManager.SignOut(DefaultAuthenticationTypes.ApplicationCookie);
            return RedirectToAction("Index", "Home");
        }

        /// <summary>The same answer for existing and unknown accounts, and for right and wrong passwords.</summary>
        private ActionResult TooManyAttempts(Attempt attempt, string what, object model)
        {
            if (attempt.NewlyReached != null)
            {
                ErrorLog.Current?.Warn("Too many " + what + " attempts; limit reached: " + attempt.NewlyReached);
            }

            var minutes = Math.Max(1, (int)Math.Ceiling(attempt.RetryAfter.TotalMinutes));
            Response.StatusCode = 429;
            Response.TrySkipIisCustomErrors = true;
            Response.AppendHeader("Retry-After", (minutes * 60).ToString(CultureInfo.InvariantCulture));
            ModelState.AddModelError(string.Empty, "Too many attempts. Please try again in " + minutes + (minutes == 1 ? " minute." : " minutes."));
            return View(model);
        }

        private void AddErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        private ActionResult RedirectToLocal(string returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction("Index", "Home");
        }
    }
}
