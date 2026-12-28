using System;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Accounts;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Interfaces;
using FitLife360.Services.Accounts;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;
using Microsoft.AspNet.Identity.Owin;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Accounts, roles and their history. The service repeats every permission check.</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    [MissingTableError("~/Areas/Admin/Views/Users/NotReady.cshtml")]
    public class UsersController : AdminControllerBase
    {
        private readonly IUserAdminService _injected;

        public UsersController()
        {
        }

        public UsersController(IUserAdminService service)
        {
            _injected = service;
        }

        private IUserAdminService Users => _injected ?? new UserAdminService(Db, HttpContext.GetOwinContext().GetUserManager<ApplicationUserManager>());

        // GET: /admin/users?q=&role=&status=&page=
        public async Task<ActionResult> Index(string q, string role, AccountStatus? status, int page = 1)
        {
            var criteria = new UserListCriteria { Query = q, Role = role, Status = status, Page = page };
            var result = await Users.SearchAsync(criteria, CurrentActor);
            if (!result.Succeeded)
            {
                return ResultForFailure(result);
            }

            ViewBag.Title = "Users";
            return View(new UsersIndexViewModel { Criteria = criteria, Results = result.Value });
        }

        // GET: /admin/users/details/{id}
        public async Task<ActionResult> Details(string id)
        {
            var result = await Users.GetDetailsAsync(id, CurrentActor);
            if (!result.Succeeded)
            {
                return ResultForFailure(result);
            }

            ViewBag.Title = result.Value.FullName;
            return View(result.Value);
        }

        // GET: /admin/users/history?q=&userId=&type=&page=
        public async Task<ActionResult> History(string q, string userId, AccountAuditAction? type, int page = 1)
        {
            var criteria = new AccountAuditCriteria { Query = q, UserId = userId, Action = type, Page = page };
            var result = await Users.SearchHistoryAsync(criteria, CurrentActor);
            if (!result.Succeeded)
            {
                return ResultForFailure(result);
            }

            ViewBag.Title = "Account history";
            return View(new UserHistoryViewModel { Criteria = criteria, Results = result.Value });
        }

        // GET: /admin/users/create
        public ActionResult Create()
        {
            ViewBag.Title = "Create user";
            return View(new CreateUserInput());
        }

        // POST: /admin/users/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(CreateUserInput input)
        {
            ViewBag.Title = "Create user";
            if (!ModelState.IsValid)
            {
                return View(input);
            }

            var result = await Users.CreateAsync(input, CurrentActor);
            if (!result.Succeeded)
            {
                AddErrors(result);
                return ResultForFailure(result) ?? View(input);
            }

            FlashSuccess("The account was created as a Member. Create a password link next, so that the person can choose a password.");
            return ToDetails(result.Value);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Activate(string id)
        {
            return Finish(await Users.ActivateAsync(id, CurrentActor), "The account is active again.", ToDetails(id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Deactivate(string id, string reason)
        {
            return Finish(await Users.DeactivateAsync(id, reason, CurrentActor), "The account was deactivated. Open sessions end within a minute.", ToDetails(id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Lock(string id, LockDuration? duration, string reason)
        {
            return Finish(await Users.LockAsync(id, duration ?? default(LockDuration), reason, CurrentActor), "The account was locked. Open sessions end within a minute.", ToDetails(id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Unlock(string id)
        {
            return Finish(await Users.UnlockAsync(id, CurrentActor), "The account was unlocked.", ToDetails(id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> AddRole(string id, string role, string password)
        {
            return Finish(await Users.AddRoleAsync(id, role, password, CurrentActor), "The role " + AccountRules.KnownRole(role) + " was added." + (AccountRules.KnownRole(role) == RoleNames.Admin ? " The person has to log in again." : string.Empty), ToDetails(id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveRole(string id, string role)
        {
            return Finish(await Users.RemoveRoleAsync(id, role, CurrentActor), "The role " + AccountRules.KnownRole(role) + " was removed. The person has to log in again.", ToDetails(id));
        }

        // The link is shown in this answer only: never stored, logged or put into a redirect.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ResetLink(string id, string password)
        {
            var result = await Users.CreateResetCodeAsync(id, password, CurrentActor);
            if (!result.Succeeded)
            {
                return Finish(result, null, ToDetails(id));
            }

            var code = result.Value;
            ViewBag.Title = "Password link";
            return View(new ResetLinkViewModel
            {
                UserId = code.UserId,
                FullName = code.FullName,
                Email = code.Email,
                IsLocked = code.IsLocked,
                Url = Url.Action("ResetPassword", "Account", new { area = "", userId = code.UserId, code = code.Code }, SiteSettings.RequireHttps ? "https" : Request.Url.Scheme)
            });
        }

        private ActionResult ToDetails(string id) => RedirectToAction("Details", new { id });
    }
}
