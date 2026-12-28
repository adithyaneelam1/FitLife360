using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FitLife360.Data;
using FitLife360.Data.Identity;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// Shared settings and helpers for HTTP end-to-end tests against the separate TEST site.
    /// Opt-in via FITLIFE360_E2E_BASEURL (e.g. http://localhost:8361). Every test first checks that
    /// the configured database is FitLife360_Test, so the development database can never be used.
    /// </summary>
    internal static class TestEnvironment
    {
        public const string TestDatabaseName = "FitLife360_Test";

        private static readonly Regex TokenField = new Regex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");

        public static string BaseUrl => Environment.GetEnvironmentVariable("FITLIFE360_E2E_BASEURL")?.TrimEnd('/');

        public static string AppDataPath =>
            Environment.GetEnvironmentVariable("FITLIFE360_E2E_APPDATA")
            ?? Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\TestSite\FitLife360.Web\App_Data"));

        /// <summary>Marks the test Inconclusive unless a test-site URL is set and the database is the test database.</summary>
        public static void RequireTestSite()
        {
            if (string.IsNullOrEmpty(BaseUrl))
            {
                Assert.Inconclusive("Set FITLIFE360_E2E_BASEURL (e.g. http://localhost:8361) to run end-to-end tests against the test site.");
            }

            using (var db = new FitLife360DbContext())
            {
                if (!string.Equals(db.Database.Connection.Database, TestDatabaseName, StringComparison.OrdinalIgnoreCase))
                {
                    Assert.Inconclusive("End-to-end tests only run against " + TestDatabaseName + ".");
                }
            }
        }

        public static string Token(string html)
        {
            var match = TokenField.Match(html);
            Assert.IsTrue(match.Success, "Anti-forgery field not found on page.");
            return WebUtility.HtmlDecode(match.Groups[1].Value);
        }

        public static string NewPassword() => "Aa1!" + Guid.NewGuid().ToString("N").Substring(0, 16);

        public static string NewEmail(string kind) => "e2e-" + kind + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + "@example.test";

        /// <summary>Creates a confirmed test account in FitLife360_Test with the given roles; returns its password.</summary>
        public static string CreateAccount(string email, params string[] roles)
        {
            if (!email.StartsWith("e2e-") || !email.EndsWith("@example.test"))
            {
                throw new ArgumentException("Only e2e-…@example.test accounts may be created by tests.");
            }

            var password = NewPassword();
            using (var db = new FitLife360DbContext())
            using (var users = new UserManager<ApplicationUser>(new UserStore<ApplicationUser>(db)))
            {
                // Same user-name rules as the site's ApplicationUserManager (email addresses as user names).
                users.UserValidator = new UserValidator<ApplicationUser>(users) { AllowOnlyAlphanumericUserNames = false, RequireUniqueEmail = true };
                var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FirstName = "E2E", LastName = roles.Length > 0 ? roles[0] : "Member" };
                var created = users.Create(user, password);
                Assert.IsTrue(created.Succeeded, string.Join(" ", created.Errors));
                foreach (var role in roles)
                {
                    Assert.IsTrue(users.AddToRole(user.Id, role).Succeeded);
                }
            }

            return password;
        }

        public static void DeleteAccounts(IEnumerable<string> emails)
        {
            using (var db = new FitLife360DbContext())
            {
                foreach (var email in emails.Where(e => e.StartsWith("e2e-") && e.EndsWith("@example.test")))
                {
                    db.Database.ExecuteSqlCommand("DELETE FROM dbo.AspNetUsers WHERE Email = @p0", email);
                }
            }
        }

        public static TestBrowser SignIn(string email, string password)
        {
            var browser = new TestBrowser(BaseUrl);
            var login = browser.Get("/account/login");
            var result = browser.Post("/account/login", new Dictionary<string, string>
            {
                { "__RequestVerificationToken", Token(login.Body) },
                { "Email", email },
                { "Password", password }
            });
            Assert.AreEqual(302, result.Status, "Sign-in failed for " + email);
            return browser;
        }
    }

    internal sealed class TestResponse
    {
        public int Status { get; set; }

        public string Location { get; set; }

        public string ContentType { get; set; }

        public string NoSniff { get; set; }

        public string CacheControl { get; set; }

        public string Body { get; set; }
    }

    /// <summary>Minimal cookie-keeping browser without automatic redirects.</summary>
    internal sealed class TestBrowser
    {
        private readonly string _base;
        private readonly CookieContainer _cookies = new CookieContainer();

        public TestBrowser(string baseUrl)
        {
            _base = baseUrl;
        }

        public TestResponse Get(string path) => Send("GET", path, null);

        public TestResponse Post(string path, IDictionary<string, string> form) => Send("POST", path, form);

        /// <summary>
        /// POSTs a form and reads the answer line by line, each with its time of arrival. Closes the
        /// connection after maxLines, like leaving the page.
        /// </summary>
        public List<Tuple<TimeSpan, string>> PostLines(string path, IDictionary<string, string> form, int maxLines, out int status)
        {
            var request = (HttpWebRequest)WebRequest.Create(_base + path);
            request.Method = "POST";
            request.AllowAutoRedirect = false;
            request.CookieContainer = _cookies;
            request.ContentType = "application/x-www-form-urlencoded";
            var bytes = Encoding.UTF8.GetBytes(string.Join("&", form.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value))));
            using (var stream = request.GetRequestStream())
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            HttpWebResponse response;
            try
            {
                response = (HttpWebResponse)request.GetResponse();
            }
            catch (WebException ex) when (ex.Response != null)
            {
                response = (HttpWebResponse)ex.Response;
            }

            status = (int)response.StatusCode;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var lines = new List<Tuple<TimeSpan, string>>();
            var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8);
            string line;
            while (lines.Count < maxLines && (line = reader.ReadLine()) != null)
            {
                lines.Add(Tuple.Create(clock.Elapsed, line));
            }

            request.Abort();
            return lines;
        }

        /// <summary>POSTs a form using the anti-forgery token found on the given page.</summary>
        public TestResponse PostFrom(TestResponse page, string path, IDictionary<string, string> fields = null)
        {
            var form = new Dictionary<string, string>(fields ?? new Dictionary<string, string>())
            {
                ["__RequestVerificationToken"] = TestEnvironment.Token(page.Body)
            };
            return Post(path, form);
        }

        /// <summary>POSTs multipart/form-data (one file field plus text fields) with the page's anti-forgery token.</summary>
        public TestResponse PostFileFrom(TestResponse page, string path, IDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content)
        {
            var boundary = "----FitLife360E2E" + Guid.NewGuid().ToString("N");
            var all = new Dictionary<string, string>(fields ?? new Dictionary<string, string>())
            {
                ["__RequestVerificationToken"] = TestEnvironment.Token(page.Body)
            };

            using (var body = new MemoryStream())
            {
                void Write(string text)
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    body.Write(bytes, 0, bytes.Length);
                }

                foreach (var kv in all)
                {
                    Write("--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + kv.Key + "\"\r\n\r\n" + (kv.Value ?? string.Empty) + "\r\n");
                }

                if (fileField != null)
                {
                    // No file chosen: browsers still send the part, with an empty file name and no bytes.
                    Write("--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + fileField + "\"; filename=\"" + (fileName ?? string.Empty) + "\"\r\nContent-Type: " + (contentType ?? "application/octet-stream") + "\r\n\r\n");
                    if (content != null)
                    {
                        body.Write(content, 0, content.Length);
                    }
                    Write("\r\n");
                }

                Write("--" + boundary + "--\r\n");
                return SendRaw("POST", path, "multipart/form-data; boundary=" + boundary, body.ToArray());
            }
        }

        /// <summary>Follows a redirect response with a GET.</summary>
        public TestResponse Follow(TestResponse redirect)
        {
            Assert.AreEqual(302, redirect.Status, "Expected a redirect.");
            var location = redirect.Location;
            if (location.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                location = new Uri(location).PathAndQuery;
            }

            return Get(location);
        }

        private TestResponse Send(string method, string path, IDictionary<string, string> form)
        {
            if (form == null)
            {
                return SendRaw(method, path, null, null);
            }

            var body = string.Join("&", form.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value ?? string.Empty)));
            return SendRaw(method, path, "application/x-www-form-urlencoded", Encoding.UTF8.GetBytes(body));
        }

        /// <summary>GET that also returns the Content-Type and X-Content-Type-Options headers.</summary>
        public TestResponse GetWithHeaders(string path) => SendRaw("GET", path, null, null);

        private TestResponse SendRaw(string method, string path, string contentType, byte[] bytes)
        {
            var request = (HttpWebRequest)WebRequest.Create(_base + path);
            request.Method = method;
            request.AllowAutoRedirect = false;
            request.CookieContainer = _cookies;
            request.Timeout = 120000;
            if (bytes != null)
            {
                request.ContentType = contentType;
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream())
                {
                    stream.Write(bytes, 0, bytes.Length);
                }
            }

            HttpWebResponse response;
            try
            {
                response = (HttpWebResponse)request.GetResponse();
            }
            catch (WebException ex) when (ex.Response != null)
            {
                response = (HttpWebResponse)ex.Response;
            }

            using (response)
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                return new TestResponse
                {
                    Status = (int)response.StatusCode,
                    Location = response.Headers["Location"],
                    ContentType = response.ContentType,
                    NoSniff = response.Headers["X-Content-Type-Options"],
                    CacheControl = response.Headers["Cache-Control"] ?? string.Empty,
                    Body = reader.ReadToEnd()
                };
            }
        }
    }
}
