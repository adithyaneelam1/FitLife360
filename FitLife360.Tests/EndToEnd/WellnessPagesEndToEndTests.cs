using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Common.Constants;
using FitLife360.Data;
using FitLife360.Services.Wellness;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.FitnessPagesEndToEndTests;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>The yoga and wellness pages through real HTTP requests. Creates and deletes only its own "ZqYoga" rows.</summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class WellnessPagesEndToEndTests
    {
        private readonly List<string> _emails = new List<string>();
        private string _key;

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
            _key = "ZqYoga" + Guid.NewGuid().ToString("N").Substring(0, 8);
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
                db.Database.ExecuteSqlCommand(
                    @"DELETE b FROM dbo.YogaBookings b JOIN dbo.YogaClasses c ON c.Id = b.YogaClassId WHERE c.Title LIKE @p0;
                      DELETE FROM dbo.YogaClasses WHERE Title LIKE @p0;
                      DELETE FROM dbo.WellnessContents WHERE Title LIKE @p0;
                      DELETE FROM dbo.Trainers WHERE DisplayName LIKE @p0;", _key + "%");
            }

            DeleteAccounts(_emails);
        }

        private TestBrowser As(string role)
        {
            var email = NewEmail(role.ToLowerInvariant());
            _emails.Add(email);
            return SignIn(email, CreateAccount(email, role));
        }

        private int Id(string sql)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Database.SqlQuery<int>(sql, _key + "%").Single();
            }
        }

        private Dictionary<string, string> ClassForm(string capacity)
        {
            return Form("Input.Title", _key + " Class", "Input.Description", "Bring a mat", "Input.Style", "Hatha", "Input.Difficulty", "Beginner",
                "Input.StartsAt", YogaRules.ToIndia(DateTime.UtcNow).Date.AddDays(3).ToString("yyyy-MM-dd") + "T06:30", "Input.DurationMinutes", "60", "Input.Capacity", capacity,
                "Input.Price", "250.50", "Input.IsOnline", "true", "Input.MeetingUrl", "https://meet.example.test/" + _key);
        }

        [TestMethod]
        public void Pages_EnforceSignInRolesAndAntiForgery()
        {
            var visitor = new TestBrowser(BaseUrl);
            foreach (var path in new[] { "/yoga", "/yoga?query=x&style=Hatha&difficulty=Beginner&online=true&page=2147483647", "/yoga/instructors?q=x", "/wellness", "/wellness?type=Breathing" })
            {
                Page(visitor, path);
            }

            StringAssert.Contains(Page(visitor, "/yoga?online=false").Body, "<option value=\"false\" selected=\"selected\">");
            foreach (var path in new[] { "/yoga/details/missing", "/yoga/details", "/wellness/details/missing" })
            {
                Assert.AreEqual(404, visitor.Get(path).Status, path);
            }

            var personal = new[] { "/yogabookings", "/yogaclasses" };
            var adminOnly = new[] { "/admin/wellness", "/admin/wellness/create?type=Breathing" };
            foreach (var path in personal.Concat(adminOnly))
            {
                Assert.AreEqual(302, visitor.Get(path).Status, path);
            }

            var member = As(RoleNames.Member);
            foreach (var path in personal)
            {
                Page(member, path);
            }

            foreach (var path in adminOnly.Concat(new[] { "/yogaclasses/create" }))
            {
                Assert.AreEqual(403, member.Get(path).Status, path);
            }

            Assert.AreEqual(400, member.Post("/yogabookings/book/1", Form()).Status);
            Assert.AreEqual(400, member.Post("/yogaclasses/create", ClassForm("1")).Status);

            var admin = As(RoleNames.Admin);
            foreach (var path in adminOnly.Concat(new[] { "/yogaclasses", "/admin/wellness?type=Article&query=x" }))
            {
                Page(admin, path);
            }
        }

        [TestMethod]
        public void YogaJourney_CreatePublishBookCancel()
        {
            var instructor = As(RoleNames.Member);
            var admin = As(RoleNames.Admin);
            instructor.Follow(instructor.PostFrom(Page(instructor, "/trainerprofile"), "/trainerprofile", Form("Input.DisplayName", _key + " Coach", "Input.Bio", "About me", "Input.Specialties", "Yoga", "Input.City", "Pune", "Input.YearsOfExperience", "5")));
            Review(admin, "trainers", Id("SELECT Id FROM dbo.Trainers WHERE DisplayName LIKE @p0"), "Approved");

            var create = Page(instructor, "/yogaclasses/create");
            var bad = ClassForm("0");
            bad["Input.MeetingUrl"] = "";
            var invalid = instructor.PostFrom(create, "/yogaclasses/create", bad);
            Assert.AreEqual(200, invalid.Status);
            StringAssert.Contains(invalid.Body, "Places must be between 1 and 500.");
            StringAssert.Contains(invalid.Body, "T06:30");
            var editor = instructor.Follow(instructor.PostFrom(create, "/yogaclasses/create", ClassForm("1")));
            StringAssert.Contains(editor.Body, "The class was saved as a draft.");
            StringAssert.Contains(editor.Body, "T06:30");

            var id = Id("SELECT Id FROM dbo.YogaClasses WHERE Title LIKE @p0");
            var visitor = new TestBrowser(BaseUrl);
            Assert.IsFalse(Page(visitor, "/yoga?query=" + _key).Body.Contains(_key + " Class"));
            var published = Submit(instructor, editor, "/yogaclasses/setpublished");
            StringAssert.Contains(published.Body, "The class is public and can be booked.");
            StringAssert.Contains(Page(visitor, "/yoga/instructors?q=" + _key).Body, "1 upcoming class");

            var slug = System.Text.RegularExpressions.Regex.Match(Page(visitor, "/yoga?query=" + _key).Body, "/yoga/details/([a-z0-9-]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups[1].Value;
            var details = Page(visitor, "/yoga/details/" + slug);
            StringAssert.Contains(details.Body, "Log in to book");
            StringAssert.Contains(details.Body, "6:30 AM");
            Assert.IsFalse(details.Body.Contains("meet.example.test"), "The meeting link is not public.");

            // Two members ask for the last place at the same time; only one may get it.
            var members = new[] { As(RoleNames.Member), As(RoleNames.Member) };
            var pages = members.Select(m => Page(m, "/yoga/details/" + slug)).ToArray();
            Task.WaitAll(Enumerable.Range(0, 2).Select(i => Task.Run(() => SubmitRaw(members[i], pages[i], "/yogabookings/book"))).ToArray());
            Assert.AreEqual(1, Id("SELECT COUNT(*) FROM dbo.YogaBookings b JOIN dbo.YogaClasses c ON c.Id = b.YogaClassId WHERE c.Title LIKE @p0"));
            var booked = members.Single(m => Page(m, "/yogabookings").Body.Contains(_key + " Class"));
            var refused = members.Single(m => m != booked);
            StringAssert.Contains(Page(refused, "/yoga/details/" + slug).Body, "This class is full.");
            Assert.AreEqual(404, refused.Get("/yogaclasses/edit/" + id).Status);

            // The member cancels, books again, then the instructor cancels the class.
            var bookings = Page(booked, "/yogabookings");
            StringAssert.Contains(bookings.Body, "https://meet.example.test/" + _key);
            var cancelled = Submit(booked, bookings, "/yogabookings/cancel");
            StringAssert.Contains(cancelled.Body, "You cancelled");
            Assert.IsFalse(cancelled.Body.Contains("meet.example.test"));
            Submit(booked, Page(booked, "/yoga/details/" + slug), "/yogabookings/book");

            var manage = Page(instructor, "/yogaclasses/edit/" + id);
            StringAssert.Contains(manage.Body, "Booked (1 of 1)");
            var closed = Submit(instructor, manage, "/yogaclasses/cancel", "reason", "The studio is closed");
            StringAssert.Contains(closed.Body, "The studio is closed");
            StringAssert.Contains(Page(booked, "/yogabookings").Body, "The studio is closed");
            Assert.AreEqual(404, visitor.Get("/yoga/details/" + slug).Status);
        }

        [TestMethod]
        public void WellnessJourney_AdminPublishesBreathingExercise()
        {
            var admin = As(RoleNames.Admin);
            var path = "/admin/wellness/create";
            var create = Page(admin, path + "?type=Breathing");
            StringAssert.Contains(create.Body, "Breathe in (sec)");
            Assert.IsFalse(Page(admin, path).Body.Contains("Breathe in (sec)"));

            var form = Form("Input.Type", "Breathing", "Input.Title", _key + " Breath", "Input.Summary", "Calm", "Input.Body", "Sit <b>still</b>", "Input.InhaleSeconds", "4", "Input.ExhaleSeconds", "6");
            var refused = admin.PostFrom(create, path, form);
            Assert.AreEqual(400, refused.Status, "HTML is refused.");
            form["Input.Body"] = "Sit still";
            var invalid = admin.PostFrom(create, path, form);
            StringAssert.Contains(invalid.Body, "Breathing exercises need breathe in, breathe out and rounds.");
            form["Input.Rounds"] = "10";
            var edit = admin.Follow(admin.PostFrom(create, path, form));

            var visitor = new TestBrowser(BaseUrl);
            var slug = (_key + "-breath").ToLowerInvariant();
            Assert.AreEqual(404, visitor.Get("/wellness/details/" + slug).Status);
            Submit(admin, edit, "/admin/wellness/setpublished");
            var details = Page(visitor, "/wellness/details/" + slug);
            StringAssert.Contains(details.Body, "data-rounds=\"10\"");
            StringAssert.Contains(details.Body, "wellness");
            StringAssert.Contains(Page(visitor, "/wellness?type=Breathing&query=" + _key).Body, slug);
            Assert.IsFalse(Page(visitor, "/wellness?type=Article&query=" + _key).Body.Contains(slug));
        }
    }
}
