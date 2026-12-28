using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using FitLife360.Common.Constants;
using FitLife360.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>Error pages and sign-in limits through real HTTP requests.</summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class SiteProtectionEndToEndTests
    {
        private readonly List<string> _emails = new List<string>();

        [TestInitialize]
        public void Initialize() => RequireTestSite();

        [TestCleanup]
        public void Cleanup() => DeleteAccounts(_emails);

        private string Account(out string email)
        {
            email = NewEmail("limits");
            _emails.Add(email);
            return CreateAccount(email, RoleNames.Member);
        }

        private static TestResponse Login(TestBrowser browser, string email, string password)
        {
            return browser.PostFrom(browser.Get("/account/login"), "/account/login", new Dictionary<string, string> { { "Email", email }, { "Password", password } });
        }

        private static void ShowsPage(string path, int status, string heading)
        {
            var page = new TestBrowser(BaseUrl).Get(path);
            Assert.AreEqual(status, page.Status, path);
            StringAssert.Contains(page.Body, heading, path);
            StringAssert.StartsWith(page.ContentType, "text/html", path);
            foreach (var technical in new[] { "Server Error in", "Stack Trace", "IIS 10", "Exception", "Version Information", "X-SourceFiles" })
            {
                Assert.IsFalse(page.Body.Contains(technical), path + " shows " + technical);
            }
        }

        [TestMethod]
        public void InvalidAddresses_ShowAFriendlyPage()
        {
            foreach (var path in new[] { "/nope", "/nope/a/b/c/d/e", "/home/nope", "/admin/nope", "/missing.html", "/content/", "/uploads/foods/missing.jpg", "/foods/details/missing" })
            {
                ShowsPage(path, path == "/content/" ? 403 : 404, "Page not found");
            }

            ShowsPage("/foods/details/%3Cb%3E", 400, "Request not accepted");
            ShowsPage("/a%2A/b:c", 400, "Request not accepted");
        }

        [TestMethod]
        public void AddressWithoutAUsableNumber_IsNotFound_NotAServerError()
        {
            var password = Account(out var email);
            var member = SignIn(email, password);
            foreach (var path in new[] { "/weight/edit/abc", "/dietplanner/details", "/fooddiary/edit/99999999999999" })
            {
                var page = member.Get(path);
                Assert.AreEqual(404, page.Status, path);
                StringAssert.Contains(page.Body, "Page not found");
            }
        }

        [TestMethod]
        public void HtmlInAForm_IsRefusedWithAFriendlyPage()
        {
            var browser = new TestBrowser(BaseUrl);
            var page = Login(browser, "<script>alert(1)</script>", "x");
            Assert.AreEqual(400, page.Status);
            StringAssert.Contains(page.Body, "Request not accepted");
        }

        [TestMethod]
        public void WrongPasswords_AreLimited_WithoutLockingTheAccount()
        {
            var password = Account(out var email);
            var owner = SignIn(email, password); // the owner's browser is known from now on
            var stranger = new TestBrowser(BaseUrl);
            for (var i = 0; i < 5; i++)
            {
                var wrong = Login(stranger, email, "Wrong-Password-1!");
                Assert.AreEqual(200, wrong.Status);
                StringAssert.Contains(wrong.Body, "Invalid email or password.");
            }

            // Also with the right password, in a new browser, and with a spelling that SQL Server treats as the same address.
            foreach (var spelling in new[] { email, email.ToUpperInvariant(), "\uFF45" + email.Substring(1) })
            {
                var refused = Login(new TestBrowser(BaseUrl), spelling, password);
                Assert.AreEqual(429, refused.Status, spelling);
                StringAssert.Contains(refused.Body, "Too many attempts. Please try again in 15 minutes.");
            }

            var home = owner.Get("/");
            Assert.AreEqual(302, owner.PostFrom(home, "/account/logoff").Status);
            Assert.AreEqual(302, Login(owner, email, password).Status, "strangers can't keep the owner out");
            Assert.AreEqual(200, owner.Get("/tracking").Status);
            using (var db = new FitLife360DbContext())
            {
                var user = db.Users.AsNoTracking().Single(u => u.Email == email);
                Assert.IsNull(user.LockoutEndDateUtc);
                Assert.AreEqual(0, user.AccessFailedCount);
            }
        }

        [TestMethod]
        public void UnknownAccount_IsLimitedInTheSameWay()
        {
            var email = NewEmail("nobody");
            var browser = new TestBrowser(BaseUrl);
            var statuses = Enumerable.Range(0, 6).Select(i => Login(browser, email, "Wrong-Password-1!").Status).ToList();
            CollectionAssert.AreEqual(new[] { 200, 200, 200, 200, 200, 429 }, statuses, "the answers must not show whether an account exists");
        }
    }
}
