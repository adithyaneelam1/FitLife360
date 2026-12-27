using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Services.Fitness;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>The fitness pages through real HTTP requests. Creates and deletes only its own "ZqFit" rows.</summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class FitnessPagesEndToEndTests
    {
        private readonly List<string> _emails = new List<string>();
        private string _key;

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
            _key = "ZqFit" + Guid.NewGuid().ToString("N").Substring(0, 8);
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
                var like = _key + "%";
                db.Database.ExecuteSqlCommand(
                    @"DELETE FROM dbo.WorkoutPlans WHERE Name LIKE @p0;
                      DELETE FROM dbo.Exercises WHERE Name LIKE @p0;
                      DELETE FROM dbo.Trainers WHERE DisplayName LIKE @p0;
                      DELETE m FROM dbo.GymMemberships m JOIN dbo.GymMembershipPlans p ON p.Id = m.GymMembershipPlanId JOIN dbo.Gyms g ON g.Id = p.GymId WHERE g.Name LIKE @p0;
                      DELETE FROM dbo.Gyms WHERE Name LIKE @p0;", like);
            }

            DeleteAccounts(_emails);
        }

        private TestBrowser As(string role)
        {
            var email = NewEmail(role.ToLowerInvariant());
            _emails.Add(email);
            return SignIn(email, CreateAccount(email, role));
        }

        internal static Dictionary<string, string> Form(params string[] pairs)
        {
            return Enumerable.Range(0, pairs.Length / 2).ToDictionary(i => pairs[2 * i], i => pairs[(2 * i) + 1]);
        }

        /// <summary>The first form on the page whose action starts with the path: its action and hidden fields.</summary>
        internal static Tuple<string, Dictionary<string, string>> FindForm(string html, string path)
        {
            foreach (Match form in Regex.Matches(html, "<form[^>]*action=\"([^\"]+)\"[^>]*>(.*?)</form>", RegexOptions.Singleline))
            {
                var action = WebUtility.HtmlDecode(form.Groups[1].Value);
                if (action.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                {
                    var fields = new Dictionary<string, string>();
                    foreach (Match input in Regex.Matches(form.Groups[2].Value, "<input[^>]*type=\"hidden\"[^>]*>"))
                    {
                        fields[Regex.Match(input.Value, "name=\"([^\"]+)\"").Groups[1].Value] = WebUtility.HtmlDecode(Regex.Match(input.Value, "value=\"([^\"]*)\"").Groups[1].Value);
                    }

                    return Tuple.Create(action, fields);
                }
            }

            Assert.Fail("No form posts to " + path);
            return null;
        }

        /// <summary>Submits a form found on the page with its hidden fields plus the given values, and follows the redirect.</summary>
        internal static TestResponse Submit(TestBrowser browser, TestResponse page, string path, params string[] pairs)
        {
            var response = browser.Follow(SubmitRaw(browser, page, path, pairs));
            Assert.AreEqual(200, response.Status);
            return response;
        }

        internal static TestResponse SubmitRaw(TestBrowser browser, TestResponse page, string path, params string[] pairs)
        {
            var form = FindForm(page.Body, path);
            foreach (var pair in Form(pairs))
            {
                form.Item2[pair.Key] = pair.Value;
            }

            return browser.Post(form.Item1, form.Item2);
        }

        internal static TestResponse Page(TestBrowser browser, string path)
        {
            var page = browser.Get(path);
            Assert.AreEqual(200, page.Status, path);
            return page;
        }

        /// <summary>Opens the listing in the Admin queue and decides.</summary>
        internal static void Review(TestBrowser admin, string kind, int id, string decision, string note = "")
        {
            var page = Page(admin, "/admin/" + kind + "/review/" + id);
            Submit(admin, page, "/admin/" + kind + "/review", "decision", decision, "note", note);
        }

        private Dictionary<string, string> GymForm(string city = "Hyderabad") => Form("Name", _key + " Gym", "AddressLine", "1 Test Road", "City", city, "State", "Telangana", "PostalCode", "500001", "Description", "Line one\r\nLine two");

        private int RegisterGym(TestBrowser owner)
        {
            var response = owner.PostFrom(Page(owner, "/mygyms/register"), "/mygyms/register", GymForm());
            Assert.AreEqual(302, response.Status);
            return int.Parse(response.Location.Split('/').Last());
        }

        private int Id(string sql)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Database.SqlQuery<int>(sql, _key + "%").Single();
            }
        }

        [TestMethod]
        public void Pages_EnforceSignInRolesAndAntiForgery()
        {
            var visitor = new TestBrowser(BaseUrl);
            foreach (var path in new[] { "/", "/gyms", "/gyms?q=x&city=y&page=2147483647", "/trainers", "/exercises?muscle=Chest&equipment=None&difficulty=Beginner", "/workouts?goal=Strength&difficulty=Beginner" })
            {
                Page(visitor, path);
            }

            StringAssert.Contains(Page(visitor, "/exercises?muscle=Chest").Body, "<option selected=\"selected\" value=\"Chest\">");
            StringAssert.Contains(Page(visitor, "/workouts?goal=FatLoss").Body, "<option selected=\"selected\" value=\"FatLoss\">Fat loss</option>");

            foreach (var path in new[] { "/gyms/details/missing", "/trainers/details/missing", "/exercises/details/missing", "/workouts/details/missing", "/gyms/details" })
            {
                Assert.AreEqual(404, visitor.Get(path).Status, path);
            }

            var personal = new[] { "/mygyms", "/mygyms/register", "/memberships", "/trainerprofile", "/workoutplans" };
            var adminOnly = new[] { "/admin/gyms", "/admin/trainers", "/admin/exercises", "/admin/exercises/create" };
            foreach (var path in personal.Concat(adminOnly))
            {
                Assert.AreEqual(302, visitor.Get(path).Status, path);
            }

            var member = As(RoleNames.Member);
            foreach (var path in personal)
            {
                Page(member, path);
            }

            foreach (var path in adminOnly.Concat(new[] { "/workoutplans/create" }))
            {
                Assert.AreEqual(403, member.Get(path).Status, path);
            }

            Assert.AreEqual(400, member.Post("/mygyms/register", GymForm()).Status);
            Assert.AreEqual(400, member.Post("/memberships/request/1", Form()).Status);
            Assert.AreEqual(403, member.PostFrom(Page(member, "/mygyms/register"), "/admin/gyms/review/1", Form("decision", "Approved")).Status);

            var admin = As(RoleNames.Admin);
            foreach (var path in adminOnly.Concat(new[] { "/admin", "/admin/gyms?status=Approved", "/workoutplans/create" }))
            {
                Page(admin, path);
            }
        }

        [TestMethod]
        public void GymJourney_RegisterReviewPlanRequestApprove()
        {
            var owner = As(RoleNames.Member);
            var register = Page(owner, "/mygyms/register");
            var bad = GymForm();
            bad["PostalCode"] = "12";
            bad["City"] = "";
            var invalid = owner.PostFrom(register, "/mygyms/register", bad);
            Assert.AreEqual(200, invalid.Status);
            StringAssert.Contains(invalid.Body, "PIN code must be 6 digits.");
            StringAssert.Contains(invalid.Body, "The City field is required.");

            var gym = RegisterGym(owner);
            var visitor = new TestBrowser(BaseUrl);
            var slug = (_key + "-gym-hyderabad").ToLowerInvariant();
            Assert.AreEqual(404, visitor.Get("/gyms/details/" + slug).Status, "Pending gyms must not be public.");
            Assert.IsFalse(visitor.Get("/gyms?q=" + _key).Body.Contains(_key + " Gym"));

            // Plans: validation, then a valid one.
            var addPlan = "/mygyms/addplan/" + gym;
            var badPlan = owner.PostFrom(Page(owner, addPlan), addPlan, Form("Input.Name", "Quarterly", "Input.DurationMonths", "0", "Input.Price", "-5"));
            Assert.AreEqual(200, badPlan.Status);
            StringAssert.Contains(badPlan.Body, "Duration must be between 1 and 36 months.");
            StringAssert.Contains(badPlan.Body, "Price must be between");
            var manage = owner.Follow(owner.PostFrom(Page(owner, addPlan), addPlan, Form("Input.Name", "Quarterly", "Input.DurationMonths", "3", "Input.Price", "4500.50")));
            StringAssert.Contains(manage.Body, "4,500.50");

            // Another member cannot open or change this gym.
            var member = As(RoleNames.Member);
            Assert.AreEqual(404, member.Get("/mygyms/manage/" + gym).Status);
            Assert.AreEqual(404, member.Get("/mygyms/edit/" + gym).Status);
            Assert.AreEqual(404, member.PostFrom(Page(member, "/mygyms/register"), "/mygyms/edit/" + gym, GymForm()).Status);

            var admin = As(RoleNames.Admin);
            StringAssert.Contains(Page(admin, "/admin/gyms").Body, _key + " Gym");
            Review(admin, "gyms", gym, "Approved");
            StringAssert.Contains(Page(visitor, "/gyms?q=" + _key + "&city=Hyderabad").Body, "/gyms/details/" + slug);
            Assert.IsFalse(Page(visitor, "/gyms?q=" + _key + "&city=Pune").Body.Contains("/gyms/details/" + slug));
            StringAssert.Contains(Page(visitor, "/gyms/details/" + slug).Body, "Log in to request");

            // A double click sends the request twice at the same time; only one may be saved.
            var details = Page(member, "/gyms/details/" + slug);
            Task.WaitAll(Enumerable.Range(0, 2).Select(i => Task.Run(() => SubmitRaw(member, details, "/memberships/request"))).ToArray());
            var count = Id("SELECT COUNT(*) FROM dbo.GymMemberships m JOIN dbo.GymMembershipPlans p ON p.Id = m.GymMembershipPlanId JOIN dbo.Gyms g ON g.Id = p.GymId WHERE g.Name LIKE @p0");
            Assert.AreEqual(1, count);
            StringAssert.Contains(Page(member, "/memberships").Body, "Waiting for the gym");

            // The owner approves with a date; past dates are refused.
            manage = Page(owner, "/mygyms/manage/" + gym);
            var refused = Submit(owner, manage, "/mygyms/approve", "startsOn", MembershipRules.Today.AddDays(-1).ToString("yyyy-MM-dd"));
            StringAssert.Contains(refused.Body, "The start date cannot be in the past.");
            var approved = Submit(owner, refused, "/mygyms/approve", "startsOn", MembershipRules.Today.ToString("yyyy-MM-dd"));
            StringAssert.Contains(approved.Body, "The membership was approved.");
            StringAssert.Contains(Page(member, "/memberships").Body, MembershipRules.EndDate(MembershipRules.Today, 3).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));

            // Editing the name sends the gym back to review; an outdated form is refused.
            var edit = Page(owner, "/mygyms/edit/" + gym);
            var changed = GymForm();
            changed["Name"] = _key + " Renamed";
            changed["RowVersion"] = WebUtility.HtmlDecode(Regex.Match(edit.Body, "id=\"RowVersion\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            Assert.AreEqual(302, owner.PostFrom(edit, "/mygyms/edit/" + gym, changed).Status);
            Assert.AreEqual(404, visitor.Get("/gyms/details/" + slug).Status);
            var stale = owner.PostFrom(edit, "/mygyms/edit/" + gym, changed);
            Assert.AreEqual(200, stale.Status);
            StringAssert.Contains(stale.Body, "Someone else changed this item");
        }

        [TestMethod]
        public void TrainerJourney_ProfileReviewExerciseAndWorkoutPlan()
        {
            var trainer = As(RoleNames.Member);
            var admin = As(RoleNames.Admin);
            var visitor = new TestBrowser(BaseUrl);
            StringAssert.Contains(Page(trainer, "/workoutplans").Body, "Only approved trainers can create workout plans.");

            var saved = trainer.PostFrom(Page(trainer, "/trainerprofile"), "/trainerprofile", Form("Input.DisplayName", _key + " Coach", "Input.Bio", "About me", "Input.Specialties", "Strength", "Input.City", "Pune", "Input.YearsOfExperience", "5"));
            StringAssert.Contains(trainer.Follow(saved).Body, "An Admin still has to approve your profile.");
            var trainerSlug = (_key + "-coach").ToLowerInvariant();
            Assert.AreEqual(404, visitor.Get("/trainers/details/" + trainerSlug).Status);
            Review(admin, "trainers", Id("SELECT Id FROM dbo.Trainers WHERE DisplayName LIKE @p0"), "Approved");
            StringAssert.Contains(Page(visitor, "/trainers?q=" + _key + "&city=Pune").Body, "/trainers/details/" + trainerSlug);

            // Admin adds and publishes an exercise.
            var added = admin.Follow(admin.PostFrom(Page(admin, "/admin/exercises/create"), "/admin/exercises/create", Form("Input.Name", _key + " Press", "Input.Instructions", "Step 1\r\nStep 2", "Input.PrimaryMuscleGroup", "Chest", "Input.Equipment", "None", "Input.Difficulty", "Beginner")));
            var exerciseSlug = (_key + "-press").ToLowerInvariant();
            Assert.AreEqual(404, visitor.Get("/exercises/details/" + exerciseSlug).Status);
            Submit(admin, added, "/admin/exercises/setpublished");
            Page(visitor, "/exercises/details/" + exerciseSlug);
            StringAssert.Contains(Page(visitor, "/exercises?query=" + _key + "&muscle=Chest").Body, "/exercises/details/" + exerciseSlug);
            var exerciseId = Id("SELECT Id FROM dbo.Exercises WHERE Name LIKE @p0").ToString();

            // The trainer builds and publishes a plan.
            var editor = trainer.Follow(trainer.PostFrom(Page(trainer, "/workoutplans/create"), "/workoutplans/create", Form("Input.Name", _key + " Plan", "Input.Description", "Plan text", "Input.Goal", "Strength", "Input.Difficulty", "Beginner", "Input.DurationWeeks", "4", "Input.DaysPerWeek", "1")));
            var empty = Submit(trainer, editor, "/workoutplans/setpublished");
            StringAssert.Contains(empty.Body, "Add at least one exercise to every day.");
            var neither = SubmitRaw(trainer, empty, "/workoutplans/addexercise", "NewExercise.ExerciseId", exerciseId, "NewExercise.DayNumber", "1", "NewExercise.Sets", "3");
            Assert.AreEqual(200, neither.Status);
            StringAssert.Contains(neither.Body, "Enter either reps or time, not both.");
            var built = Submit(trainer, neither, "/workoutplans/addexercise", "NewExercise.ExerciseId", exerciseId, "NewExercise.DayNumber", "1", "NewExercise.Sets", "3", "NewExercise.Reps", "8-12");
            StringAssert.Contains(built.Body, "8-12 reps");

            var planId = Id("SELECT Id FROM dbo.WorkoutPlans WHERE Name LIKE @p0");
            var planSlug = (_key + "-plan").ToLowerInvariant();
            Assert.AreEqual(404, visitor.Get("/workouts/details/" + planSlug).Status);
            var stranger = As(RoleNames.Member);
            Assert.AreEqual(404, stranger.Get("/workoutplans/edit/" + planId).Status);
            Submit(trainer, built, "/workoutplans/setpublished");
            StringAssert.Contains(Page(visitor, "/workouts/details/" + planSlug).Body, _key + " Press");
            StringAssert.Contains(Page(visitor, "/workouts?query=" + _key + "&goal=Strength").Body, "/workouts/details/" + planSlug);

            // Suspending the trainer hides the profile and the plan.
            Review(admin, "trainers", Id("SELECT Id FROM dbo.Trainers WHERE DisplayName LIKE @p0"), "Suspended", "Checking a complaint");
            Assert.AreEqual(404, visitor.Get("/trainers/details/" + trainerSlug).Status);
            Assert.AreEqual(404, visitor.Get("/workouts/details/" + planSlug).Status);
            StringAssert.Contains(Page(trainer, "/trainerprofile").Body, "Checking a complaint");
        }
    }
}
