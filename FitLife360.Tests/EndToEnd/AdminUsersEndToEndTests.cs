using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Data.Identity;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>User management through real HTTP requests. Creates and deletes only its own accounts and their history.</summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class AdminUsersEndToEndTests
    {
        private readonly List<string> _emails = new List<string>();
        private string _adminPassword;

        [TestInitialize]
        public void Initialize() => RequireTestSite();

        [TestCleanup]
        public void Cleanup()
        {
            using (var db = new FitLife360DbContext())
            {
                foreach (var email in _emails)
                {
                    db.Database.ExecuteSqlCommand("DELETE a FROM dbo.AccountAuditLog a JOIN dbo.AspNetUsers u ON u.Id IN (a.TargetUserId, a.ActorUserId) WHERE u.Email = @p0", email);
                }
            }

            DeleteAccounts(_emails);
        }

        private string Email(string kind)
        {
            var email = NewEmail(kind);
            _emails.Add(email);
            return email;
        }

        private TestBrowser Admin()
        {
            var email = Email("admin");
            _adminPassword = CreateAccount(email, RoleNames.Admin);
            return SignIn(email, _adminPassword);
        }

        private static ApplicationUser User(string email)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Users.AsNoTracking().Include(u => u.Roles).Single(u => u.Email == email);
            }
        }

        private static Dictionary<string, string> Form(params string[] pairs)
        {
            return Enumerable.Range(0, pairs.Length / 2).ToDictionary(i => pairs[i * 2], i => pairs[(i * 2) + 1]);
        }

        private static TestResponse TrySignIn(string email, string password)
        {
            var browser = new TestBrowser(BaseUrl);
            return browser.PostFrom(browser.Get("/account/login"), "/account/login", Form("Email", email, "Password", password));
        }

        [TestMethod]
        public void OnlyAdmins_CanOpenOrChangeAccounts()
        {
            var target = Email("target");
            CreateAccount(target, RoleNames.Member);
            var id = User(target).Id;
            Assert.AreEqual(302, new TestBrowser(BaseUrl).Get("/admin/users").Status);

            foreach (var role in new[] { RoleNames.Member, RoleNames.Trainer, RoleNames.FoodEditor })
            {
                var email = Email(role.ToLowerInvariant());
                var browser = SignIn(email, CreateAccount(email, role));
                foreach (var page in new[] { "/admin/users", "/admin/users/create", "/admin/users/history", "/admin/users/details/" + id })
                {
                    Assert.AreEqual(403, browser.Get(page).Status, role + " " + page);
                }

                var home = browser.Get("/");
                foreach (var action in new[] { "deactivate", "lock", "addrole", "removerole", "resetlink", "unlock", "activate" })
                {
                    Assert.AreEqual(403, browser.PostFrom(home, "/admin/users/" + action + "/" + id, Form("role", RoleNames.Admin)).Status, role + " " + action);
                }
            }

            Assert.IsTrue(User(target).IsActive);
        }

        [TestMethod]
        public void Posts_WithoutAntiForgeryToken_ChangeNothing()
        {
            var admin = Admin();
            var target = Email("target");
            CreateAccount(target, RoleNames.Member);
            var id = User(target).Id;
            foreach (var action in new[] { "deactivate", "lock", "addrole", "removerole", "resetlink" })
            {
                Assert.AreEqual(400, admin.Post("/admin/users/" + action + "/" + id, Form("role", RoleNames.Member, "duration", "OneDay")).Status, action);
                Assert.AreEqual(404, admin.Get("/admin/users/" + action + "/" + id).Status, "GET " + action);
            }

            Assert.AreEqual(400, admin.Post("/admin/users/create", Form("FirstName", "a", "LastName", "b", "Email", Email("never"))).Status);
            var user = User(target);
            Assert.IsTrue(user.IsActive && user.LockoutEndDateUtc == null && user.Roles.Count == 1);
        }

        [TestMethod]
        public void WholeLife_OfAnAccount()
        {
            var admin = Admin();
            var email = Email("new");

            // Create without a password, then the owner chooses one through the link.
            var created = admin.PostFrom(admin.Get("/admin/users/create"), "/admin/users/create", Form("FirstName", "Zq", "LastName", "New", "Email", email));
            var page = admin.Follow(created);
            StringAssert.Contains(page.Body, "Not chosen yet");
            var id = User(email).Id;
            var link = admin.PostFrom(page, "/admin/users/resetlink/" + id);
            Assert.AreEqual(200, link.Status);
            var url = new Uri(WebUtility.HtmlDecode(Regex.Match(link.Body, "id=\"reset-link\"[^>]*value=\"([^\"]+)\"").Groups[1].Value)).PathAndQuery;

            var password = NewPassword();
            var owner = new TestBrowser(BaseUrl);
            var form = owner.Get(url);
            Assert.AreEqual(200, form.Status);
            Func<string, string> hidden = name => WebUtility.HtmlDecode(Regex.Match(form.Body, "name=\"" + name + "\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            var fields = Form("UserId", hidden("UserId"), "Code", hidden("Code"), "Password", password, "ConfirmPassword", password);
            Assert.AreEqual(302, owner.PostFrom(form, "/account/resetpassword", fields).Status);
            var again = new TestBrowser(BaseUrl);
            StringAssert.Contains(again.PostFrom(again.Get(url), "/account/resetpassword", fields).Body, "not valid any more");
            Assert.AreEqual(302, TrySignIn(email, password).Status);

            // Lock, unlock, deactivate, activate.
            page = admin.Get("/admin/users/details/" + id);
            Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/lock/" + id, Form("duration", "OneDay", "reason", "test")).Status);
            StringAssert.Contains(TrySignIn(email, password).Body, "This account is locked");
            Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/unlock/" + id).Status);
            Assert.AreEqual(302, TrySignIn(email, password).Status);
            Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/deactivate/" + id).Status);
            StringAssert.Contains(TrySignIn(email, password).Body, "deactivated");
            Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/activate/" + id).Status);

            // A second Admin needs the first one's password.
            var refused = admin.Follow(admin.PostFrom(page, "/admin/users/addrole/" + id, Form("role", RoleNames.Admin, "password", "Wrong-1!")));
            StringAssert.Contains(refused.Body, "That is not your password");
            Assert.AreEqual(1, User(email).Roles.Count);
            var added = admin.Follow(admin.PostFrom(page, "/admin/users/addrole/" + id, Form("role", RoleNames.Admin, "password", _adminPassword)));
            StringAssert.Contains(added.Body, "The role Admin was added.");
            Assert.AreEqual(200, SignIn(email, password).Get("/admin/users").Status);

            // Losing the role: the second Admin's open session can't manage accounts any more.
            var second = SignIn(email, password);
            Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/removerole/" + id, Form("role", RoleNames.Admin)).Status);
            Assert.AreNotEqual(200, second.Get("/admin/users").Status);

            StringAssert.Contains(admin.Get("/admin/users?q=" + Uri.EscapeDataString(email)).Body, id);
            var history = admin.Get("/admin/users/history?userId=" + id).Body;
            foreach (var text in new[] { "Account created", "Password link created", "New password chosen by the owner", "Account locked", "Account unlocked", "Account deactivated", "Account activated", "Role added", "Role removed" })
            {
                StringAssert.Contains(history, text);
            }
        }

        /// <summary>Takes a little over a minute: open sessions are compared with the database once a minute.</summary>
        [TestMethod]
        public void OpenSessions_FollowAccountChanges_WithinAMinute()
        {
            var admin = Admin();
            var sessions = new Dictionary<string, TestBrowser>();
            var ids = new Dictionary<string, string>();
            foreach (var kind in new[] { "locked", "deactivated", "roleremoved", "reset", "editor", "unchanged" })
            {
                var email = Email(kind);
                sessions[kind] = SignIn(email, CreateAccount(email, RoleNames.Member));
                ids[kind] = User(email).Id;
                Assert.AreEqual(200, sessions[kind].Get("/dietplanner").Status, kind);
            }

            var home = admin.Get("/admin/users");
            Action<string, string, Dictionary<string, string>> change = (action, kind, form) =>
                Assert.AreEqual(302, admin.PostFrom(home, "/admin/users/" + action + "/" + ids[kind], form).Status, action);
            change("lock", "locked", Form("duration", "OneDay"));
            change("deactivate", "deactivated", Form());
            change("removerole", "roleremoved", Form("role", RoleNames.Member));
            change("addrole", "editor", Form("role", RoleNames.FoodEditor));

            var link = admin.PostFrom(home, "/admin/users/resetlink/" + ids["reset"]);
            StringAssert.Contains(link.CacheControl, "no-store", "the page shows a one-time link");
            var url = new Uri(WebUtility.HtmlDecode(Regex.Match(link.Body, "id=\"reset-link\"[^>]*value=\"([^\"]+)\"").Groups[1].Value)).PathAndQuery;
            var owner = new TestBrowser(BaseUrl);
            var page = owner.Get(url);
            var code = WebUtility.HtmlDecode(Regex.Match(page.Body, "name=\"Code\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            var password = NewPassword();
            Assert.AreEqual(302, owner.PostFrom(page, "/account/resetpassword", Form("UserId", ids["reset"], "Code", code, "Password", password, "ConfirmPassword", password)).Status);

            Thread.Sleep(TimeSpan.FromSeconds(62));
            foreach (var kind in new[] { "locked", "deactivated", "roleremoved", "reset" })
            {
                Assert.AreEqual(302, sessions[kind].Get("/dietplanner").Status, kind + " must be logged out");
            }

            Assert.AreEqual(200, sessions["unchanged"].Get("/dietplanner").Status);
            sessions["editor"].Get("/"); // the check happens on this request, the next one has the new roles
            Assert.AreEqual(200, sessions["editor"].Get("/admin/foods").Status, "an added role arrives without logging in again");
        }

        [TestMethod]
        public void OwnAccount_HasNoButtonsThatEndItsAccess()
        {
            var admin = Admin();
            var id = User(_emails[0]).Id;
            var page = admin.Get("/admin/users/details/" + id);
            Assert.AreEqual(200, page.Status);
            Assert.IsFalse(page.Body.Contains("deactivate-account") || page.Body.Contains("lock-account") || page.Body.Contains("remove-Admin") || page.Body.Contains("reset-password"));
            foreach (var action in new[] { "deactivate", "lock", "removerole", "resetlink" })
            {
                Assert.AreEqual(302, admin.PostFrom(page, "/admin/users/" + action + "/" + id, Form("role", RoleNames.Admin, "duration", "OneDay", "password", _adminPassword)).Status);
            }

            var user = User(_emails[0]);
            Assert.IsTrue(user.IsActive && user.LockoutEndDateUtc == null && user.Roles.Count == 1);
        }
    }
}
