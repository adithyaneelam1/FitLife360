using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Core.Wellness;
using FitLife360.Data;
using FitLife360.Services.Wellness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>Yoga and wellness services against SQL Server. Every test runs in a transaction that is rolled back.</summary>
    [TestClass]
    [TestCategory("Integration")]
    public class WellnessServicesIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _key;
        private Trainer _trainer;
        private Actor _instructor, _member, _other, _admin;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _key = Guid.NewGuid().ToString("N").Substring(0, 8);
            _instructor = Person("instructor");
            _member = Person("member", RoleNames.Member);
            _other = Person("other", RoleNames.Member);
            _admin = Person("admin", RoleNames.Admin);
            _trainer = new Trainer { UserId = _instructor.UserId, DisplayName = "ZqCoach " + _key, Slug = "zqcoach-" + _key, Specialties = "Yoga", City = "Pune", Status = ListingStatus.Approved };
            _db.Trainers.Add(_trainer);
            _db.SaveChanges();
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private Actor Person(string name, params string[] roles) => new Actor(name + "-" + _key, name, roles);

        private YogaClassService Classes => new YogaClassService(_db);

        private WellnessContentService Content => new WellnessContentService(_db);

        private static string V(byte[] version) => Convert.ToBase64String(version);

        private static void Ok(OperationResult result) => Assert.IsTrue(result.Succeeded, string.Join(" ", result.Errors));

        private static void Fails(OperationErrorKind kind, OperationResult result)
        {
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(kind, result.ErrorKind, string.Join(" ", result.Errors));
        }

        private static DateTime InDays(int days) => YogaRules.ToIndia(DateTime.UtcNow).Date.AddDays(days).AddHours(7);

        private YogaClassInput Form(int days = 3, int capacity = 2) => new YogaClassInput
        {
            Title = "ZqYoga " + _key, Description = "Line 1\nLine 2", Style = YogaStyle.Hatha, Difficulty = DifficultyLevel.Beginner, StartsAt = InDays(days),
            DurationMinutes = 60, Capacity = capacity, Price = 250.50m, IsOnline = true, MeetingUrl = "https://meet.example.test/" + _key
        };

        private YogaClass Class(int id) => _db.YogaClasses.AsNoTracking().Single(c => c.Id == id);

        private string Version(int id) => V(Class(id).RowVersion);

        private YogaBooking Booking(Actor actor) => _db.YogaBookings.AsNoTracking().Single(b => b.MemberUserId == actor.UserId);

        private async Task<int> ClassAsync(YogaClassInput form = null, bool published = true)
        {
            var created = await Classes.CreateAsync(form ?? Form(), _instructor);
            Ok(created);
            if (published)
            {
                Ok(await Classes.SetPublishedAsync(created.Value, true, Version(created.Value), _instructor));
            }

            return created.Value;
        }

        private Task<OperationResult> BookAsync(int id, Actor actor) => Classes.BookAsync(id, Version(id), actor);

        /// <summary>Moves a class into the past, which the service never allows.</summary>
        private void StartNow(int id)
        {
            _db.Database.ExecuteSqlCommand("UPDATE dbo.YogaClasses SET StartsAtUtc = DATEADD(minute, -5, SYSUTCDATETIME()) WHERE Id = @p0", id);

            // The website uses a new context for every request; this one still holds the old time.
            _db.Entry(_db.YogaClasses.Single(c => c.Id == id)).Reload();
        }

        [TestMethod]
        public async Task OnlyApprovedTrainersCreateClasses()
        {
            Assert.IsTrue(await Classes.CanCreateAsync(_instructor));
            foreach (var actor in new[] { _member, _admin, null })
            {
                Assert.IsFalse(await Classes.CanCreateAsync(actor));
                Fails(OperationErrorKind.Forbidden, await Classes.CreateAsync(Form(), actor));
            }

            _trainer.Status = ListingStatus.Suspended;
            _db.SaveChanges();
            Fails(OperationErrorKind.Forbidden, await Classes.CreateAsync(Form(), _instructor));
        }

        [TestMethod]
        public async Task Create_RejectsPastAndOverlappingClasses()
        {
            Fails(OperationErrorKind.Validation, await Classes.CreateAsync(Form(-1), _instructor));
            await ClassAsync(published: false);

            var overlap = Form();
            overlap.StartsAt = overlap.StartsAt.Value.AddMinutes(59);
            Fails(OperationErrorKind.Validation, await Classes.CreateAsync(overlap, _instructor));
            overlap.StartsAt = overlap.StartsAt.Value.AddMinutes(1);
            Ok(await Classes.CreateAsync(overlap, _instructor));
        }

        [TestMethod]
        public async Task PublicPages_ShowOnlyPublishedClassesOfApprovedInstructors()
        {
            var id = await ClassAsync(published: false);
            var slug = Class(id).Slug;
            var criteria = new YogaClassCriteria { Query = _key };
            Assert.IsNull(await Classes.GetPublicAsync(slug, null));
            Assert.AreEqual(0, (await Classes.SearchPublicAsync(criteria)).TotalCount);
            Assert.AreEqual(0, (await Classes.ListInstructorsAsync(_key, 1)).TotalCount);

            Ok(await Classes.SetPublishedAsync(id, true, Version(id), _instructor));
            Ok(await BookAsync(id, _member));
            var row = (await Classes.SearchPublicAsync(criteria)).Items.Single();
            Assert.AreEqual(1, row.PlacesLeft);
            Assert.AreEqual(1, (await Classes.ListInstructorsAsync(_key, 1)).Items.Single().UpcomingClasses);

            var details = await Classes.GetPublicAsync(slug, _member);
            Assert.IsNull(details.Class.MeetingUrl, "The meeting link is only for people who booked.");
            Assert.IsTrue(details.IsBooked);
            Assert.IsFalse(details.IsOwn);
            Assert.IsTrue((await Classes.GetPublicAsync(slug, _instructor)).IsOwn);
            Assert.IsFalse((await Classes.GetPublicAsync(slug, null)).IsBooked);

            _trainer.Status = ListingStatus.Suspended;
            _db.SaveChanges();
            Assert.IsNull(await Classes.GetPublicAsync(slug, null));
            Assert.AreEqual(0, (await Classes.SearchPublicAsync(criteria)).TotalCount);
            Fails(OperationErrorKind.NotFound, await BookAsync(id, _other));
        }

        [TestMethod]
        public async Task Search_CombinesFilters()
        {
            await ClassAsync();
            Func<YogaClassCriteria, Task<int>> count = async c => (await Classes.SearchPublicAsync(c)).TotalCount;
            Assert.AreEqual(1, await count(new YogaClassCriteria { Instructor = _trainer.Slug, Style = YogaStyle.Hatha, Difficulty = DifficultyLevel.Beginner, Online = true }));
            Assert.AreEqual(0, await count(new YogaClassCriteria { Instructor = _trainer.Slug, Online = false }));
            Assert.AreEqual(0, await count(new YogaClassCriteria { Instructor = _trainer.Slug, Style = YogaStyle.Pranayama }));
            Assert.AreEqual(0, await count(new YogaClassCriteria { Instructor = "missing-" + _key }));
        }

        [TestMethod]
        public async Task Booking_StopsAtCapacityAndCanBeRepeatedAfterCancelling()
        {
            var id = await ClassAsync(Form(capacity: 1));
            Fails(OperationErrorKind.Forbidden, await BookAsync(id, null));
            Fails(OperationErrorKind.Validation, await BookAsync(id, _instructor));
            Ok(await BookAsync(id, _member));
            Fails(OperationErrorKind.Conflict, await BookAsync(id, _member));
            Fails(OperationErrorKind.Conflict, await BookAsync(id, _other));

            var mine = (await Classes.GetMyBookingsAsync(_member)).Single();
            Assert.AreEqual(250.50m, mine.AgreedPrice);
            Assert.IsNotNull(mine.MeetingUrl);

            Fails(OperationErrorKind.NotFound, await Classes.CancelBookingAsync(mine.Id, V(mine.RowVersion), _other));
            Ok(await Classes.CancelBookingAsync(mine.Id, V(mine.RowVersion), _member));
            Fails(OperationErrorKind.Conflict, await Classes.CancelBookingAsync(mine.Id, V(Booking(_member).RowVersion), _member));
            Assert.IsNull((await Classes.GetMyBookingsAsync(_member)).Single().MeetingUrl);

            Ok(await BookAsync(id, _member));
            Assert.AreEqual(mine.Id, Booking(_member).Id, "Booking again reuses the same record.");
        }

        [TestMethod]
        public async Task Booking_RefusesDraftsStartedClassesAndOutdatedPages()
        {
            var id = await ClassAsync(published: false);
            Fails(OperationErrorKind.NotFound, await BookAsync(id, _member));
            Ok(await Classes.SetPublishedAsync(id, true, Version(id), _instructor));

            var seen = Version(id);
            var changed = Form();
            changed.Price = 999;
            changed.RowVersion = seen;
            Ok(await Classes.UpdateAsync(id, changed, _instructor));
            Fails(OperationErrorKind.Conflict, await Classes.BookAsync(id, seen, _member));
            Ok(await BookAsync(id, _member));

            StartNow(id);
            Fails(OperationErrorKind.NotFound, await BookAsync(id, _other));
            var late = await Classes.CancelBookingAsync(Booking(_member).Id, V(Booking(_member).RowVersion), _member);
            Fails(OperationErrorKind.Conflict, late);
            Assert.AreEqual("The class has already started.", late.Errors.Single());
            late = await Classes.CancelAsync(id, "Late", Version(id), _instructor);
            Fails(OperationErrorKind.Conflict, late);
            Assert.AreEqual("This class has already started and cannot be changed.", late.Errors.Single());
        }

        [TestMethod]
        public async Task BookedClass_KeepsItsTimeAndPlace()
        {
            var id = await ClassAsync();
            Ok(await BookAsync(id, _member));
            Ok(await BookAsync(id, _other));

            var form = Form(4);
            form.RowVersion = Version(id);
            Fails(OperationErrorKind.Conflict, await Classes.UpdateAsync(id, form, _instructor));
            form = Form(capacity: 1);
            form.RowVersion = Version(id);
            Fails(OperationErrorKind.Validation, await Classes.UpdateAsync(id, form, _instructor));
            form = Form(capacity: 5);
            form.Description = "New text";
            form.RowVersion = Version(id);
            Ok(await Classes.UpdateAsync(id, form, _instructor));
            Fails(OperationErrorKind.Conflict, await Classes.UpdateAsync(id, form, _instructor));

            Fails(OperationErrorKind.Conflict, await Classes.SetPublishedAsync(id, false, Version(id), _instructor));
            Fails(OperationErrorKind.Conflict, await Classes.DeleteAsync(id, Version(id), _instructor));
        }

        [TestMethod]
        public async Task CancelledClass_IsFinalAndTellsWhoBooked()
        {
            var id = await ClassAsync();
            Ok(await BookAsync(id, _member));
            Fails(OperationErrorKind.Validation, await Classes.CancelAsync(id, " ", Version(id), _instructor));
            Ok(await Classes.CancelAsync(id, "I am unwell", Version(id), _instructor));

            var mine = (await Classes.GetMyBookingsAsync(_member)).Single();
            Assert.AreEqual("I am unwell", mine.CancelReason);
            Assert.IsNull(mine.MeetingUrl);
            Assert.IsNull(await Classes.GetPublicAsync(Class(id).Slug, null));
            Fails(OperationErrorKind.Conflict, await Classes.SetPublishedAsync(id, true, Version(id), _instructor));
            Ok(await Classes.CreateAsync(Form(), _instructor));
        }

        [TestMethod]
        public async Task Management_IsForTheInstructorAndAdmins()
        {
            var id = await ClassAsync();
            Ok(await BookAsync(id, _member));
            Assert.IsNull(await Classes.GetManageableAsync(id, _member));
            Assert.AreEqual(0, (await Classes.GetParticipantsAsync(id, _member)).Count);
            Fails(OperationErrorKind.NotFound, await Classes.CancelAsync(id, "No", Version(id), _other));
            Assert.AreEqual(0, (await Classes.ListManageableAsync(_member, 1)).TotalCount);

            Assert.AreEqual(1, (await Classes.ListManageableAsync(_instructor, 1)).TotalCount);
            Assert.AreEqual("Deleted account", (await Classes.GetParticipantsAsync(id, _instructor)).Single().Name);
            Assert.IsNotNull(await Classes.GetManageableAsync(id, _admin));
            Ok(await Classes.CancelAsync(id, "Closed by Admin", Version(id), _admin));
        }

        [TestMethod]
        public async Task Class_WithoutBookingsCanBeDeleted()
        {
            var id = await ClassAsync(published: false);
            Ok(await Classes.DeleteAsync(id, Version(id), _instructor));
            Assert.IsFalse(_db.YogaClasses.Any(c => c.Id == id));
        }

        [TestMethod]
        public async Task WellnessContent_IsAdminOnlyAndPublicAfterPublishing()
        {
            var form = new WellnessContentInput { Type = WellnessContentType.Breathing, Title = "ZqBreath " + _key, Summary = "Calm", Body = "Sit.\nBreathe.", InhaleSeconds = 4, ExhaleSeconds = 6, Rounds = 10, DurationMinutes = 9 };
            Fails(OperationErrorKind.Forbidden, await Content.CreateAsync(form, _member));
            var created = await Content.CreateAsync(form, _admin);
            Ok(created);
            Fails(OperationErrorKind.Validation, await Content.CreateAsync(form, _admin));

            var item = await Content.GetAsync(created.Value);
            Assert.AreEqual(0, item.HoldSeconds);
            Assert.IsNull(item.DurationMinutes, "Fields of other types are not stored.");
            Assert.IsNull(await Content.GetPublicAsync(item.Slug));
            Assert.AreEqual(0, (await Content.SearchAsync(new WellnessCriteria { Query = _key })).TotalCount);
            Assert.AreEqual(1, (await Content.SearchAsync(new WellnessCriteria { Query = _key }, publishedOnly: false)).TotalCount);

            Fails(OperationErrorKind.Forbidden, await Content.SetPublishedAsync(item.Id, true, V(item.RowVersion), _member));
            Ok(await Content.SetPublishedAsync(item.Id, true, V(item.RowVersion), _admin));
            Assert.IsNotNull(await Content.GetPublicAsync(item.Slug));
            Assert.AreEqual(1, (await Content.SearchAsync(new WellnessCriteria { Query = _key, Type = WellnessContentType.Breathing })).TotalCount);
            Assert.AreEqual(0, (await Content.SearchAsync(new WellnessCriteria { Query = _key, Type = WellnessContentType.Article })).TotalCount);

            form.RowVersion = V(item.RowVersion);
            Fails(OperationErrorKind.Conflict, await Content.UpdateAsync(item.Id, form, _admin));
            form.RowVersion = V((await Content.GetAsync(item.Id)).RowVersion);
            form.Type = WellnessContentType.Article;
            form.Rounds = 12;
            Ok(await Content.UpdateAsync(item.Id, form, _admin));
            item = await Content.GetAsync(item.Id);
            Assert.AreEqual(WellnessContentType.Breathing, item.Type, "The type is fixed.");
            Assert.AreEqual(12, item.Rounds);

            Fails(OperationErrorKind.Conflict, await Content.DeleteAsync(item.Id, V(item.RowVersion), _admin));
            Ok(await Content.SetPublishedAsync(item.Id, false, V(item.RowVersion), _admin));
            Ok(await Content.DeleteAsync(item.Id, V((await Content.GetAsync(item.Id)).RowVersion), _admin));
            Assert.IsNull(await Content.GetAsync(item.Id));
        }
    }
}
