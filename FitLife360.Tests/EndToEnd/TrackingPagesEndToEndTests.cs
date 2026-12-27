using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using FitLife360.Common.Constants;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Data;
using FitLife360.Services.Tracking;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.FitnessPagesEndToEndTests;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// Personal tracking through real HTTP requests on the test site. Creates temporary accounts and one
    /// "ZqTrack" food, and deletes only those and their own records.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class TrackingPagesEndToEndTests
    {
        private static readonly string[] Pages = { "/tracking", "/tracking?period=month", "/tracking/goals", "/tracking/reports", "/tracking/reports?period=month&date=0001-01-01", "/weight", "/weight/bmi", "/fooddiary", "/fooddiary/add?query=x", "/water", "/workoutlog", "/workoutlog/create" };

        private readonly List<string> _emails = new List<string>();
        private string _key;

        private static string Today => TrackingRules.Today.ToString("yyyy-MM-dd");

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
            _key = "ZqTrack" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (_key == null)
            {
                return;
            }

            using (var db = new FitLife360DbContext())
            {
                foreach (var email in _emails)
                {
                    foreach (var table in new[] { "FoodLogEntries", "WaterEntries", "WeightEntries", "WorkoutLogs", "TrackingProfiles" })
                    {
                        db.Database.ExecuteSqlCommand("DELETE t FROM dbo." + table + " t JOIN dbo.AspNetUsers u ON u.Id = t.UserId WHERE u.Email = @p0", email);
                    }
                }

                db.Database.ExecuteSqlCommand(
                    @"DELETE v FROM dbo.NutrientValues v JOIN dbo.NutritionProfiles p ON p.Id = v.NutritionProfileId JOIN dbo.Foods f ON f.Id = p.FoodId WHERE f.Name LIKE @p0;
                      DELETE p FROM dbo.NutritionProfiles p JOIN dbo.Foods f ON f.Id = p.FoodId WHERE f.Name LIKE @p0;
                      DELETE FROM dbo.Foods WHERE Name LIKE @p0;", _key + "%");
            }

            DeleteAccounts(_emails);
        }

        private TestBrowser As(string role)
        {
            var email = NewEmail(role.ToLowerInvariant());
            _emails.Add(email);
            return SignIn(email, CreateAccount(email, role));
        }

        private void AddFood()
        {
            using (var db = new FitLife360DbContext())
            {
                var food = new Food { Name = _key + " Rice", Slug = _key.ToLowerInvariant() + "-rice", Status = FoodStatus.Published, FoodCategoryId = db.FoodCategories.First(c => c.IsActive).Id };
                var profile = new NutritionProfile { SourceId = db.Sources.First().Id, SourceReference = "test", IsPrimary = true, VerificationStatus = VerificationStatus.Verified };
                profile.Values.Add(new NutrientValue { NutrientId = db.Nutrients.Single(n => n.Code == "ENERGY").Id, Amount = 130 });
                food.NutritionProfiles.Add(profile);
                db.Foods.Add(food);
                db.SaveChanges();
            }
        }

        private static string Link(TestResponse page, string pattern)
        {
            var match = Regex.Match(page.Body, "href=\"(" + pattern + "[^\"]*)\"", RegexOptions.IgnoreCase);
            Assert.IsTrue(match.Success, "No link to " + pattern);
            return WebUtility.HtmlDecode(match.Groups[1].Value);
        }

        [TestMethod]
        public void Pages_NeedLogin_AndAntiForgery()
        {
            var visitor = new TestBrowser(BaseUrl);
            foreach (var path in Pages)
            {
                Assert.AreEqual(302, visitor.Get(path).Status, path);
            }

            var member = As(RoleNames.Member);
            foreach (var path in Pages)
            {
                Page(member, path);
            }

            StringAssert.Contains(Page(member, "/").Body, "Personal tracking");
            Assert.AreEqual(400, member.Post("/weight/add", Form("Input.LoggedOn", Today, "Input.WeightKg", "70")).Status);
            Assert.AreEqual(400, member.Post("/water/add", Form("Input.LoggedOn", Today, "Input.AmountMl", "250")).Status);
            Assert.AreEqual(404, member.Get("/fooddiary/create?foodId=2147483647").Status);
            Assert.AreEqual(404, member.Get("/weight/edit/2147483647").Status);
        }

        [TestMethod]
        public void MemberJourney_RecordsAreShown_AndPrivate()
        {
            AddFood();
            var member = As(RoleNames.Member);

            var bad = SubmitRaw(member, Page(member, "/weight"), "/weight/add", "Input.LoggedOn", Today, "Input.WeightKg", "5");
            Assert.AreEqual(200, bad.Status);
            StringAssert.Contains(bad.Body, "Weight must be between 30 and 300 kg.");
            var weights = Submit(member, bad, "/weight/add", "Input.LoggedOn", Today, "Input.WeightKg", "70");
            StringAssert.Contains(weights.Body, "70 kg");
            var bmi = Submit(member, Page(member, "/weight/bmi"), "/weight/height", "Input.HeightCm", "175");
            StringAssert.Contains(bmi.Body, "22.9");
            StringAssert.Contains(bmi.Body, "not a medical diagnosis");

            var goals = Submit(member, Page(member, "/tracking/goals"), "/tracking/goals", "Input.DailyWaterMl", "1000", "Input.DailyCalories", "2000");
            StringAssert.Contains(goals.Body, "Your goals were saved.");
            var water = Submit(member, Page(member, "/water"), "/water/add", "Input.AmountMl", "250");
            StringAssert.Contains(water.Body, "750 ml left of 1,000 ml");

            var results = Page(member, "/fooddiary/add?query=" + _key);
            var diary = Submit(member, Page(member, Link(results, "/fooddiary/create")), "/fooddiary/create", "Input.LoggedOn", Today, "Input.Meal", "Lunch", "Input.Grams", "200");
            StringAssert.Contains(diary.Body, _key + " Rice");
            StringAssert.Contains(diary.Body, "260 kcal");
            StringAssert.Contains(diary.Body, "Not available");

            var log = Submit(member, Page(member, "/workoutlog/create"), "/workoutlog/create", "Input.LoggedOn", Today, "Input.Name", _key + " Walk", "Input.DurationMinutes", "40");
            StringAssert.Contains(log.Body, _key + " Walk");

            var dashboard = Page(member, "/tracking").Body;
            foreach (var text in new[] { "70 kg", "22.9", "260 kcal", "of 2,000 kcal today", "250 ml", "40 minutes", "chart-water" })
            {
                StringAssert.Contains(dashboard, text);
            }

            StringAssert.Contains(Page(member, "/tracking/reports?period=month").Body, "Day by day");

            // Neither another member nor an Admin can open or change these records.
            var editWeight = Link(weights, "/weight/edit/");
            var editFood = Link(diary, "/fooddiary/edit/");
            var editLog = Link(log, "/workoutlog/edit/");
            foreach (var stranger in new[] { As(RoleNames.Member), As(RoleNames.Admin) })
            {
                foreach (var path in new[] { editWeight, editFood, editLog })
                {
                    Assert.AreEqual(404, stranger.Get(path).Status, path);
                }

                var form = FindForm(Page(member, editWeight).Body, "/weight/edit");
                var attack = stranger.PostFrom(Page(stranger, "/weight"), editWeight, Form("Input.LoggedOn", Today, "Input.WeightKg", "99", "Input.RowVersion", form.Item2["Input.RowVersion"]));
                Assert.AreEqual(404, attack.Status);
                var delete = FindForm(Page(member, editFood).Body, "/fooddiary/delete");
                Assert.AreEqual(404, stranger.PostFrom(Page(stranger, "/weight"), delete.Item1, Form()).Status);
                Assert.IsFalse(Page(stranger, "/tracking").Body.Contains("70 kg"));
            }

            // The member edits and deletes.
            StringAssert.Contains(Submit(member, Page(member, editWeight), "/weight/edit", "Input.LoggedOn", Today, "Input.WeightKg", "69.5").Body, "69.5 kg");
            StringAssert.Contains(Submit(member, Page(member, editFood), "/fooddiary/delete").Body, "The entry was deleted.");
            StringAssert.Contains(Submit(member, Page(member, editLog), "/workoutlog/delete").Body, "No workouts yet.");
            StringAssert.Contains(Submit(member, Page(member, editWeight), "/weight/delete").Body, "No weights yet.");
        }
    }
}
