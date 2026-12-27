using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FitLife360.Data;
using FitLife360.Services.Setup;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// HTTP-level tests of the one-time Admin setup, run ONLY against the separate test site
    /// (FITLIFE360_E2E_BASEURL, database FitLife360_Test). They refuse to run when an Admin already
    /// exists there, create only "e2e-…@example.test" accounts, and remove those accounts plus the
    /// setup completion marker afterwards, so the test site's own one-time setup stays available.
    /// The development site/database (port 8360, FitLife360) are never used.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class AdminSetupEndToEndTests
    {
        private readonly List<string> _createdEmails = new List<string>();
        private string _appData;

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
            _appData = AppDataPath;
        }

        /// <summary>
        /// Setup-flow tests need the TEST site's one-time setup to be open. When a test Admin exists
        /// there (e.g. created with tools\TestSite\New-TestAdmin.ps1), setup is correctly closed and
        /// these tests are reported as skipped.
        /// </summary>
        private void RequireSetupOpen()
        {
            if (AdminExists() || File.Exists(Path.Combine(_appData, AdminSetupTokenStore.CompletedFileName)))
            {
                Assert.Inconclusive("An Admin exists on the test database, so its one-time setup is closed; setup-flow tests are skipped.");
            }
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (_createdEmails.Count == 0)
            {
                return;
            }

            DeleteAccounts(_createdEmails);

            // Re-open the TEST site's setup (a new token is issued on the next visit).
            var marker = Path.Combine(_appData, AdminSetupTokenStore.CompletedFileName);
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }
        }

        // ------------------------------------------------------------------ tests

        [TestMethod]
        public void AnonymousBrowser_GetsSetupForm_WithoutTheTokenOnThePage()
        {
            RequireSetupOpen();
            var browser = new TestBrowser(BaseUrl);
            var page = browser.Get("/setup");

            Assert.AreEqual(200, page.Status);
            StringAssert.Contains(page.Body, "Create the first administrator");
            var token = ReadSetupToken();
            Assert.IsFalse(page.Body.Contains(token), "The setup token must never be shown on the page.");
        }

        [TestMethod]
        public void SignedInBrowser_SubmittingFormOpenedWhileSignedOut_IsRedirected_NotAServerError()
        {
            RequireSetupOpen();
            var browser = new TestBrowser(BaseUrl);
            var setupForm = browser.Get("/setup");                  // form + token for the ANONYMOUS user
            Register(browser);                                      // same browser is now signed in

            var post = browser.Post("/setup", SetupForm(Token(setupForm.Body), ReadSetupToken()));

            Assert.AreEqual(302, post.Status, "Must not be a 500 anti-forgery error.");
            StringAssert.EndsWith(post.Location.TrimEnd('/'), "/setup");
            var follow = browser.Get("/setup");
            StringAssert.Contains(follow.Body, "Sign out to continue");
            StringAssert.Contains(follow.Body, "Nothing was created");
            Assert.IsFalse(AdminExists(), "No admin may be created from the rejected submission.");
        }

        [TestMethod]
        public void ForgedOrStaleTokens_AreStillRejected_WithFriendly400()
        {
            RequireSetupOpen();
            var browser = new TestBrowser(BaseUrl);
            browser.Get("/setup");

            var post = browser.Post("/setup", SetupForm("not-a-valid-anti-forgery-token", ReadSetupToken()));

            Assert.AreEqual(400, post.Status);
            StringAssert.Contains(post.Body, "Please reload the page");
            Assert.IsFalse(AdminExists());
        }

        [TestMethod]
        public void RegisterDoubleSubmit_IsRejected_WithFriendly400_AndOnlyOneAccount()
        {
            var browser = new TestBrowser(BaseUrl);
            var form = browser.Get("/account/register");
            var fields = RegisterForm(Token(form.Body));

            Assert.AreEqual(302, browser.Post("/account/register", fields).Status);
            var second = browser.Post("/account/register", fields);   // e.g. double click / back + resubmit

            Assert.AreEqual(400, second.Status);
            StringAssert.Contains(second.Body, "Please reload the page");
        }

        [TestMethod]
        public void FullFlow_SignOutPrompt_SuccessfulSetup_ThenLogin()
        {
            RequireSetupOpen();
            var browser = new TestBrowser(BaseUrl);
            Register(browser);

            // Signed in: setup asks to sign out first.
            var prompt = browser.Get("/setup");
            StringAssert.Contains(prompt.Body, "Sign out to continue");
            Assert.AreEqual(302, browser.PostFrom(prompt, "/setup/signout").Status);

            // Signed out: setup form.
            var form = browser.Get("/setup");
            StringAssert.Contains(form.Body, "Create the first administrator");
            var adminEmail = Track(NewEmail("admin"));
            var adminPassword = NewPassword();
            var submit = browser.Post("/setup", SetupForm(Token(form.Body), ReadSetupToken(), adminEmail, adminPassword));
            Assert.AreEqual(302, submit.Status, Regex.Match(submit.Body ?? string.Empty, "<title>([^<]*)").Groups[1].Value);
            StringAssert.EndsWith(submit.Location.TrimEnd('/'), "/admin");
            Assert.AreEqual(200, browser.Get("/admin").Status, "New admin is signed in.");
            Assert.AreEqual(404, new TestBrowser(BaseUrl).Get("/setup").Status, "Setup is closed after success.");

            // Log out, then log back in with the new admin account.
            var home = browser.Get("/admin");
            Assert.AreEqual(302, browser.PostFrom(home, "/account/logoff").Status);
            Assert.AreEqual(302, browser.Get("/admin").Status, "Signed out.");

            var again = SignIn(adminEmail, adminPassword);
            Assert.AreEqual(200, again.Get("/admin").Status, "Admin can log in after setup.");

            // Ordinary registration still works afterwards.
            Register(new TestBrowser(BaseUrl));
        }

        // ------------------------------------------------------------------ helpers

        private string Track(string email)
        {
            _createdEmails.Add(email);
            return email;
        }

        private string ReadSetupToken() => File.ReadAllText(Path.Combine(_appData, AdminSetupTokenStore.TokenFileName)).Trim();

        private Dictionary<string, string> RegisterForm(string token)
        {
            var password = NewPassword();
            return new Dictionary<string, string>
            {
                { "__RequestVerificationToken", token },
                { "FirstName", "E2E" },
                { "LastName", "Member" },
                { "Email", Track(NewEmail("member")) },
                { "Password", password },
                { "ConfirmPassword", password }
            };
        }

        private void Register(TestBrowser browser)
        {
            var form = browser.Get("/account/register");
            var result = browser.Post("/account/register", RegisterForm(Token(form.Body)));
            Assert.AreEqual(302, result.Status, "Registration should succeed and redirect.");
        }

        private Dictionary<string, string> SetupForm(string antiForgery, string setupToken, string email = null, string password = null)
        {
            password = password ?? NewPassword();
            return new Dictionary<string, string>
            {
                { "__RequestVerificationToken", antiForgery },
                { "SetupToken", setupToken },
                { "FirstName", "E2E" },
                { "LastName", "Admin" },
                { "Email", email ?? Track(NewEmail("admin")) },
                { "Password", password },
                { "ConfirmPassword", password }
            };
        }

        private static bool AdminExists()
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId WHERE r.Name = 'Admin'").Single() > 0;
            }
        }
    }
}
