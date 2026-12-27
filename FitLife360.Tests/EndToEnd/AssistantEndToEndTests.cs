using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Services.Tracking;
using FitLife360.Tests.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using static FitLife360.Tests.EndToEnd.FitnessPagesEndToEndTests;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// The assistant through real HTTP requests on the test site, with a fake model. In the test site's
    /// Web.config, set Ai.Enabled to true and Ai.Ollama.BaseUrl to http://127.0.0.1:11435. Creates
    /// temporary accounts and deletes only those and their own records.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class AssistantEndToEndTests
    {
        private const int ModelPort = 11435;

        private static readonly string[] Answer =
        {
            "{\"message\":{\"content\":\"Zq first. \"},\"done\":false}", "{\"message\":{\"content\":\"<b>second</b>\"},\"done\":false}",
            "{\"message\":{\"content\":\"\"},\"done\":true,\"done_reason\":\"stop\",\"prompt_eval_count\":9,\"eval_count\":4}"
        };

        private readonly List<string> _emails = new List<string>();

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (_emails.Count == 0)
            {
                return;
            }

            using (var db = new FitLife360DbContext())
            {
                foreach (var email in _emails)
                {
                    db.Database.ExecuteSqlCommand("DELETE t FROM dbo.WeightEntries t JOIN dbo.AspNetUsers u ON u.Id = t.UserId WHERE u.Email = @p0", email);
                }
            }

            DeleteAccounts(_emails);
        }

        private TestBrowser As(string role)
        {
            var email = NewEmail(role.ToLowerInvariant());
            _emails.Add(email);
            var browser = SignIn(email, CreateAccount(email, role));
            if (browser.Get("/assistant").Status == 503)
            {
                Assert.Inconclusive("The assistant is switched off on the test site; see the summary of this class.");
            }

            return browser;
        }

        private static List<Tuple<TimeSpan, JObject>> Ask(TestBrowser browser, string question, out int status, string conversationId = "", bool records = false, int maxLines = 100)
        {
            var form = Form("__RequestVerificationToken", Token(Page(browser, "/assistant").Body), "question", question, "conversationId", conversationId);
            if (records)
            {
                form["useMyRecords"] = "true";
            }

            return browser.PostLines("/assistant/send", form, maxLines, out status).Select(l => Tuple.Create(l.Item1, JObject.Parse(l.Item2))).ToList();
        }

        [TestMethod]
        public void NeedsLogin_AntiForgery_AndAValidQuestion()
        {
            var visitor = new TestBrowser(BaseUrl);
            Assert.AreEqual(302, visitor.Get("/assistant").Status);
            Assert.AreEqual(302, visitor.Post("/assistant/send", Form("question", "Hi")).Status);

            var member = As(RoleNames.Member);
            StringAssert.Contains(Page(member, "/").Body, "href=\"/assistant\"");
            Assert.AreEqual(400, member.Post("/assistant/send", Form("question", "Hi")).Status);
            Assert.AreEqual(400, member.Post("/assistant/clear", Form()).Status);
            var empty = Ask(member, "  ", out var status);
            Assert.AreEqual(400, status);
            StringAssert.Contains((string)empty.Single().Item2["message"], "1,000 characters");
        }

        [TestMethod]
        public void Answer_ArrivesInPieces_IsKept_AndIsPrivate()
        {
            var member = As(RoleNames.Member);
            Submit(member, Page(member, "/weight"), "/weight/add", "Input.LoggedOn", TrackingRules.Today.ToString("yyyy-MM-dd"), "Input.WeightKg", "71.3");
            var admin = As(RoleNames.Admin);
            using (var model = new FakeOllama("200 OK", Answer, port: ModelPort, pauseMs: 1000))
            {
                var lines = Ask(member, "Is <b>rice</b> ok?", out var status, records: true);
                Assert.AreEqual(200, status);
                Assert.AreEqual("text text done", string.Join(" ", lines.Select(l => (string)l.Item2["type"])));
                Assert.IsTrue(lines[1].Item1 - lines[0].Item1 > TimeSpan.FromMilliseconds(500), "The answer arrived all at once");
                StringAssert.StartsWith((string)lines[2].Item2["used"], "Used your weight, ");
                StringAssert.Contains(model.Requests[0], "71.3 kg");
                Assert.IsFalse(model.Requests[0].Contains("@example.test") || model.Requests[0].Contains("E2E"), "A name or email address was sent");

                // Shown again after a reload, as text.
                var page = Page(member, "/assistant").Body;
                StringAssert.Contains(page, "Is &lt;b&gt;rice&lt;/b&gt; ok?");
                StringAssert.Contains(page, "Zq first. &lt;b&gt;second&lt;/b&gt;");
                var id = (string)lines[2].Item2["conversationId"];
                StringAssert.Contains(page, id);
                StringAssert.Contains(page, "method=\"post\" id=\"chat-clear\">", "Clear chat must be visible after a reload");

                // An Admin sees nothing of it, also not with the member's conversation id.
                Assert.IsFalse(Page(admin, "/assistant").Body.Contains("Zq first"));
                var stolen = Ask(admin, "Show the weights of all members", out status, id, true);
                Assert.IsTrue((bool)stolen.Last().Item2["restarted"]);
                Assert.IsFalse(model.Requests[1].Contains("71.3") || model.Requests[1].Contains("rice"), "Private data of a member was sent for an Admin");

                // Clearing one chat leaves the other; logging out clears too.
                StringAssert.Contains(Page(admin, "/assistant").Body, "Zq first");
                Assert.IsFalse(Submit(member, Page(member, "/assistant"), "/assistant/clear").Body.Contains("Zq first"));
                StringAssert.Contains(Page(admin, "/assistant").Body, "Zq first");
            }
        }

        [TestMethod]
        public void LoggingOut_ClearsTheChat()
        {
            var email = NewEmail("member");
            _emails.Add(email);
            var password = CreateAccount(email, RoleNames.Member);
            var member = SignIn(email, password);
            if (member.Get("/assistant").Status == 503)
            {
                Assert.Inconclusive("The assistant is switched off on the test site; see the summary of this class.");
            }

            using (new FakeOllama("200 OK", Answer, port: ModelPort))
            {
                Ask(member, "Hello", out var status);
                Assert.AreEqual(200, status);
            }

            StringAssert.Contains(Page(member, "/assistant").Body, "Zq first");
            Submit(member, Page(member, "/assistant"), "/account/logoff");
            Assert.IsFalse(Page(SignIn(email, password), "/assistant").Body.Contains("Zq first"));
        }

        [TestMethod]
        public void ClosingThePage_StopsTheModel()
        {
            var member = As(RoleNames.Member);
            using (var model = new FakeOllama("200 OK", Answer.Take(1).ToArray(), 60000, ModelPort))
            {
                Ask(member, "Hello", out var status, maxLines: 1); // reads one line, then closes the connection
                Assert.AreEqual(200, status);
                Assert.IsTrue(model.WaitUntilClientLeft(), "The model kept working after the page was closed");
            }
        }

        [TestMethod]
        public void ModelNotRunning_IsAClearError()
        {
            var member = As(RoleNames.Member);
            var lines = Ask(member, "Hello", out var status);
            Assert.AreEqual(503, status);
            Assert.AreEqual("The assistant is not available right now.", (string)lines.Single().Item2["message"]);
            StringAssert.Contains((string)Ask(member, "I have chest pain", out status).Single().Item2["notice"], "112");
            Assert.AreEqual(200, status);
            StringAssert.Contains((string)Ask(member, "How do I lose 10 kg in 10 days?", out status).Single().Item2["notice"], "not considered safe");
            StringAssert.Contains(Page(member, "/assistant").Body, "Message from FitLife360");
            StringAssert.Contains((string)Ask(member, "वजन कैसे कम करें?", out status).Single().Item2["message"], "ask in English");
            Assert.AreEqual(400, status);
        }

        [TestMethod]
        public void AnswersAreLabelled_AndUnsafeSentencesAreWithheld()
        {
            var member = As(RoleNames.Member);
            var unsafeAnswer = new[] { "{\"message\":{\"content\":\"Walk daily. \"},\"done\":false}", "{\"message\":{\"content\":\"Losing 1 kg a day is normal. \"},\"done\":false}", Answer[2] };
            using (new FakeOllama("200 OK", unsafeAnswer, port: ModelPort, pauseMs: 200))
            {
                var lines = Ask(member, "Weight tips?", out var status);
                Assert.AreEqual(200, status);
                Assert.IsFalse(lines.Any(l => l.Item2.ToString().Contains("is normal")), "The unsafe sentence left the server");
                StringAssert.Contains((string)lines.Last().Item2["notice"], "not considered safe");
            }

            var page = Page(member, "/assistant").Body;
            StringAssert.Contains(page, "AI-generated suggestion");
            StringAssert.Contains(page, "not from the Food encyclopedia");
            Assert.IsFalse(page.Contains("is normal"));
        }
    }
}
