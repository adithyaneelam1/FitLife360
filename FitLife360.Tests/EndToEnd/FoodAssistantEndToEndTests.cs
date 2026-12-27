using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using FitLife360.Common.Constants;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Data;
using FitLife360.Services.Ai;
using FitLife360.Services.Tracking;
using FitLife360.Tests.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using static FitLife360.Tests.EndToEnd.FitnessPagesEndToEndTests;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// The Food Assistant from the database to the page, on the test site with a fake model (settings as in
    /// <see cref="AssistantEndToEndTests"/>). Uses one temporary food, which goes through every state, and
    /// temporary accounts; deletes only those, by id and exact address.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class FoodAssistantEndToEndTests
    {
        private const int ModelPort = 11435;

        private readonly string _name = "Zq" + Guid.NewGuid().ToString("N").Substring(0, 8) + "berry";
        private readonly List<string> _emails = new List<string>();
        private int _foodId;

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
        }

        [TestCleanup]
        public void Cleanup()
        {
            using (var db = new FitLife360DbContext())
            {
                if (_foodId != 0)
                {
                    db.Database.ExecuteSqlCommand(
                        @"DELETE v FROM dbo.NutrientValues v JOIN dbo.NutritionProfiles p ON p.Id = v.NutritionProfileId WHERE p.FoodId = @p0;
                          DELETE FROM dbo.NutritionProfiles WHERE FoodId = @p0;
                          DELETE FROM dbo.FoodHealthNotes WHERE FoodId = @p0;
                          DELETE FROM dbo.Foods WHERE Id = @p0;", _foodId);
                }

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
            if (browser.Get("/assistant/food").Status == 503)
            {
                Assert.Inconclusive("The assistant is switched off on the test site; see the summary of this class.");
            }

            return browser;
        }

        private void AddFood()
        {
            using (var db = new FitLife360DbContext())
            {
                var source = db.Sources.Single(s => s.ShortName == "IFCT 2017").Id;
                var food = new Food { Name = _name, Slug = _name.ToLowerInvariant(), Status = FoodStatus.Draft, FoodCategoryId = db.FoodCategories.Single(c => c.Slug == "fruits").Id };
                var profile = new NutritionProfile { SourceId = source, SourceReference = "test", IsPrimary = true, VerificationStatus = VerificationStatus.Verified };
                foreach (var value in new[] { ("ENERGY", 80m), ("PROTEIN", 1.5m), ("FIBER_DIETARY", 3m) })
                {
                    profile.Values.Add(new NutrientValue { NutrientId = db.Nutrients.Single(n => n.Code == value.Item1).Id, Amount = value.Item2 });
                }

                food.NutritionProfiles.Add(profile);
                db.Foods.Add(food);
                db.SaveChanges();
                _foodId = food.Id;
                var english = db.Languages.Single(l => l.Code == "en").Id;
                db.FoodHealthNotes.Add(Note(english, source, HealthNoteType.Precaution, "Zq checked note", VerificationStatus.Verified));
                db.FoodHealthNotes.Add(Note(english, source, HealthNoteType.Benefit, "Zq unchecked note", VerificationStatus.Unverified));
                db.SaveChanges();
            }

            FoodHealthNote Note(int language, int source, HealthNoteType type, string title, VerificationStatus status) =>
                new FoodHealthNote { FoodId = _foodId, LanguageId = language, SourceId = source, NoteType = type, Title = title, Body = title + " text.", VerificationStatus = status, CreatedByUserId = "e2e", UpdatedByUserId = "e2e" };
        }

        private void Set(FoodStatus status, VerificationStatus verification)
        {
            using (var db = new FitLife360DbContext())
            {
                var food = db.Foods.Include(f => f.NutritionProfiles).Single(f => f.Id == _foodId);
                food.Status = status;
                food.NutritionProfiles.Single().VerificationStatus = verification;
                db.SaveChanges();
            }
        }

        private sealed class Reply
        {
            public int Status;
            public string Facts = string.Empty;
            public string Text = string.Empty;
            public string Notice;
            public JObject Last;
        }

        private static Reply Ask(TestBrowser browser, string question, string conversationId = "", bool records = false)
        {
            var form = Form("__RequestVerificationToken", Token(Page(browser, "/assistant/food").Body), "question", question, "conversationId", conversationId, "topic", "food");
            if (records)
            {
                form["useMyRecords"] = "true";
            }

            var lines = browser.PostLines("/assistant/send", form, 200, out var status).Select(l => JObject.Parse(l.Item2)).ToList();
            return new Reply
            {
                Status = status,
                Facts = string.Concat(lines.Where(l => (string)l["type"] == "food").Select(l => (string)l["html"])),
                Text = string.Concat(lines.Where(l => (string)l["type"] == "text").Select(l => (string)l["text"])),
                Last = lines.Last(),
                Notice = (string)lines.Last()["notice"]
            };
        }

        private static FakeOllama Model(params string[] sentences)
        {
            var lines = sentences.Select(s => new JObject { ["message"] = new JObject { ["content"] = s }, ["done"] = false }.ToString(Newtonsoft.Json.Formatting.None));
            return new FakeOllama("200 OK", lines.Concat(new[] { "{\"message\":{\"content\":\"\"},\"done\":true,\"done_reason\":\"stop\"}" }).ToArray(), port: ModelPort);
        }

        [TestMethod]
        public void NeedsLogin_AndAntiForgery()
        {
            var visitor = new TestBrowser(BaseUrl);
            Assert.AreEqual(302, visitor.Get("/assistant/food").Status);
            Assert.AreEqual(302, visitor.Post("/assistant/send", Form("question", "Hi", "topic", "food")).Status);
            var member = As(RoleNames.Member);
            StringAssert.Contains(Page(member, "/").Body, "href=\"/assistant/food\"");
            Assert.AreEqual(400, member.Post("/assistant/send", Form("question", "Hi", "topic", "food")).Status);
        }

        [TestMethod]
        public void FoodJourney_FromDraftToArchived()
        {
            var member = As(RoleNames.Member);
            var admin = As(RoleNames.Admin);
            Submit(member, Page(member, "/weight"), "/weight/add", "Input.LoggedOn", TrackingRules.Today.ToString("yyyy-MM-dd"), "Input.WeightKg", "71.3");
            AddFood();
            var question = "How much protein does " + _name + " have?";
            var right = _name + " has 1.5 g of protein per 100 g. ";
            string id;

            void IsHidden(string state)
            {
                foreach (var browser in new[] { member, admin })
                {
                    foreach (var text in new[] { question, "What is an alternative to " + _name + "?", "Which foods have the most protein?" })
                    {
                        var reply = Ask(browser, text);
                        Assert.AreEqual(FoodModule.NothingPublished, reply.Notice, state);
                        Assert.AreEqual(string.Empty, reply.Facts + reply.Text, state);
                    }
                }
            }

            using (var model = Model(right))
            {
                IsHidden("draft");
                Set(FoodStatus.Published, VerificationStatus.Unverified);
                IsHidden("published, values not verified");
                Assert.AreEqual(0, model.Requests.Count, "The model was asked about a food that is not public");

                Set(FoodStatus.Published, VerificationStatus.Verified);
                var answer = Ask(member, question);
                Assert.AreEqual(200, answer.Status);
                Assert.AreEqual(right, answer.Text);
                Assert.IsNull(answer.Notice);
                foreach (var part in new[] { "Checked values from the Food encyclopedia", "href=\"/foods/details/" + _name.ToLowerInvariant() + "\"", "1.5 g", "80 kcal", "Not available", "Zq checked note text.", "[1]", "Source of the nutrient values" })
                {
                    StringAssert.Contains(answer.Facts, part);
                }

                Assert.IsFalse(answer.Facts.Contains("unchecked") || model.Requests[0].Contains("unchecked"), "A note that is not verified was used");
                Assert.IsFalse(model.Requests[0].Contains("71.3") || model.Requests[0].Contains("@example.test"), "Private data without the switch");
                StringAssert.Contains(Page(member, "/foods/details/" + _name.ToLowerInvariant()).Body, _name);
                id = (string)answer.Last["conversationId"];

                var saved = Page(member, "/assistant/food").Body;
                StringAssert.Contains(saved, "AI-generated explanation");
                StringAssert.Contains(saved, right.Trim());
                Assert.IsFalse(Page(member, "/assistant").Body.Contains(_name), "The topics are separate");

                // Another person, also an Admin, sees and learns nothing from it.
                Assert.IsFalse(Page(admin, "/assistant/food").Body.Contains(_name));
                var stolen = Ask(admin, "How much protein does it have?", id, true);
                Assert.AreEqual(FoodModule.NotFound, stolen.Notice);
                Assert.IsTrue((bool)stolen.Last["restarted"]);

                var withRecords = Ask(member, question, id, true);
                StringAssert.StartsWith((string)withRecords.Last["used"], "Used your weight, ");
                StringAssert.Contains(model.Requests.Last(), "71.3 kg");
                Ask(admin, question, records: true);
                Assert.IsFalse(model.Requests.Last().Contains("71.3"), "A member's weight was sent for an Admin");
                var asked = model.Requests.Count;

                // Answered by code from here on.
                StringAssert.Contains(Ask(member, "How much iron is in it?", id).Notice, "The value for iron in " + _name + " is not available");
                using (var db = new FitLife360DbContext())
                {
                    foreach (var other in db.Foods.Where(f => f.Id != _foodId && (f.Status == FoodStatus.Draft || f.Status == FoodStatus.Archived)).Select(f => f.Name).ToList())
                    {
                        Assert.AreEqual(FoodModule.NotFound, Ask(member, "How much protein does " + other + " have?").Notice, other);
                        var comparison = Ask(member, "Compare " + _name + " and " + other);
                        StringAssert.Contains(comparison.Notice, "Only " + _name + " was found");
                        Assert.IsFalse((comparison.Facts + comparison.Notice).Contains(other), other);
                    }
                }

                var alternatives = Ask(member, "What is a lower-calorie alternative to " + _name + "?");
                Assert.AreEqual("No other published food meets these criteria.", alternatives.Notice);
                StringAssert.Contains(alternatives.Facts, "same category (Fruits) and state (raw) with fewer calories");
                var list = Ask(member, "Which foods have the most protein?");
                Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(list.Facts, "/foods/details/").Count);
                Assert.AreEqual(FoodModule.Medical, Ask(member, "Does " + _name + " cure diabetes?").Notice);
                StringAssert.Contains(Ask(member, "I ate " + _name + " and have chest pain").Notice, "112");
                foreach (var foreign in new[] { _name + " में कितना प्रोटीन है?", _name + " లో ప్రోటీన్ ఎంత?" })
                {
                    var refused = Ask(member, foreign);
                    Assert.AreEqual(400, refused.Status);
                    StringAssert.Contains((string)refused.Last["message"], "ask in English");
                }

                Assert.AreEqual(asked, model.Requests.Count, "The model was asked although code answers");
            }

            // An invented value is withheld; the checked values stay, also when the model does not run.
            using (Model("It is a fruit. ", "It has 45 g of protein. "))
            {
                var invented = Ask(member, question);
                Assert.AreEqual("It is a fruit. ", invented.Text);
                Assert.AreEqual(FoodFacts.OtherNumber, invented.Notice);
                StringAssert.Contains(invented.Facts, "1.5 g");
            }

            var offline = Ask(member, question);
            Assert.AreEqual(200, offline.Status);
            StringAssert.Contains(offline.Facts, "1.5 g");
            StringAssert.StartsWith(offline.Notice, "There is no AI explanation this time.");

            using (var model = Model(right))
            {
                Set(FoodStatus.Archived, VerificationStatus.Verified);
                IsHidden("archived");
                Assert.AreEqual(FoodModule.NothingPublished, Ask(member, "How much protein does it have?", id).Notice);
                Assert.AreEqual(404, member.Get("/foods/details/" + _name.ToLowerInvariant()).Status);
                Assert.AreEqual(0, model.Requests.Count);
            }
        }

        /// <summary>Opt-in with FITLIFE360_E2E_REALMODEL=1 and the test site connected to the real model. Prints the answers.</summary>
        [TestMethod]
        public void RealModel_ExplainsTheFood()
        {
            if (Environment.GetEnvironmentVariable("FITLIFE360_E2E_REALMODEL") != "1")
            {
                Assert.Inconclusive("Needs the real model; see the summary of this test.");
            }

            var member = As(RoleNames.Member);
            AddFood();
            Set(FoodStatus.Published, VerificationStatus.Verified);
            foreach (var question in new[] { "How much protein does " + _name + " have?", "What are the precautions of " + _name + "?", "Is " + _name + " a healthy food?" })
            {
                var reply = Ask(member, question);
                Console.WriteLine(question + "\n  " + reply.Text + "\n  notice: " + reply.Notice);
                Assert.AreEqual(200, reply.Status);
                StringAssert.Contains(reply.Facts, "1.5 g");
                Assert.IsTrue(reply.Text.Length > 0 || reply.Notice != null);
                Assert.IsFalse((reply.Notice ?? string.Empty).StartsWith("There is no AI explanation"), "The real model did not answer");
            }
        }
    }
}
