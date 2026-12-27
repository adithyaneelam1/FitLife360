using System;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Fitness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>Fitness services against SQL Server. Every test runs in a transaction that is rolled back.</summary>
    [TestClass]
    [TestCategory("Integration")]
    public class FitnessServicesIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _key;
        private Actor _owner, _other, _member, _admin, _trainer;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _key = Guid.NewGuid().ToString("N").Substring(0, 8);
            _owner = Person("owner");
            _other = Person("other");
            _member = Person("member", RoleNames.Member);
            _trainer = Person("trainer");
            _admin = Person("admin", RoleNames.Admin);
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private Actor Person(string name, params string[] roles) => new Actor(name + "-" + _key, name, roles);

        private GymService Gyms => new GymService(_db);

        private GymMembershipService Memberships => new GymMembershipService(_db);

        private TrainerService Trainers => new TrainerService(_db);

        private ExerciseService Exercises => new ExerciseService(_db);

        private WorkoutPlanService Plans => new WorkoutPlanService(_db);

        private static string V(byte[] version) => Convert.ToBase64String(version);

        private static void Ok(OperationResult result) => Assert.IsTrue(result.Succeeded, string.Join(" ", result.Errors));

        private static void Fails(OperationErrorKind kind, OperationResult result)
        {
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(kind, result.ErrorKind, string.Join(" ", result.Errors));
        }

        private GymInput GymForm(string name = null) => new GymInput { Name = name ?? "ZqGym " + _key, AddressLine = "1 Test Road", City = "Zq City " + _key, State = "Telangana", Description = "Line 1\nLine 2" };

        private GymMembershipPlan Plan(int id) => _db.GymMembershipPlans.AsNoTracking().Single(p => p.Id == id);

        private GymMembership Membership(string userId) => _db.GymMemberships.AsNoTracking().OrderByDescending(m => m.Id).First(m => m.MemberUserId == userId);

        private async Task<int> GymAsync(ListingStatus status = ListingStatus.Approved)
        {
            var registered = await Gyms.RegisterAsync(GymForm(), _owner);
            Ok(registered);
            if (status != ListingStatus.Pending)
            {
                await ReviewGymAsync(registered.Value, ListingStatus.Approved);
            }

            if (status == ListingStatus.Suspended)
            {
                await ReviewGymAsync(registered.Value, status);
            }

            return registered.Value;
        }

        private async Task ReviewGymAsync(int id, ListingStatus status)
        {
            Ok(await Gyms.ReviewAsync(id, status, "Checked", V((await Gyms.GetForReviewAsync(id)).RowVersion), _admin));
        }

        private async Task<int> PlanAsync(int gymId, string name = "Monthly", int months = 1, decimal price = 1500.50m)
        {
            var added = await Memberships.AddPlanAsync(gymId, new MembershipPlanInput { Name = name, DurationMonths = months, Price = price }, _owner);
            Ok(added);
            return added.Value;
        }

        private Task<OperationResult> AskAsync(int planId, Actor actor) => Memberships.RequestAsync(planId, V(Plan(planId).RowVersion), actor);

        private TrainerInput TrainerForm(string version = null) => new TrainerInput { DisplayName = "ZqTrainer " + _key, Bio = "About", Specialties = "Strength", City = "Pune", RowVersion = version };

        private async Task<Trainer> ApprovedTrainerAsync()
        {
            Ok(await Trainers.SaveMineAsync(TrainerForm(), _trainer));
            var trainer = await Trainers.GetMineAsync(_trainer);
            Ok(await Trainers.ReviewAsync(trainer.Id, ListingStatus.Approved, null, V(trainer.RowVersion), _admin));
            return await Trainers.GetMineAsync(_trainer);
        }

        private async Task<int> ExerciseAsync(bool published = true)
        {
            var name = "ZqExercise " + Guid.NewGuid().ToString("N").Substring(0, 8);
            var created = await Exercises.CreateAsync(new ExerciseInput { Name = name, Instructions = "Steps", PrimaryMuscleGroup = MuscleGroup.Chest, Equipment = ExerciseEquipment.None, Difficulty = DifficultyLevel.Beginner }, _admin);
            Ok(created);
            if (published)
            {
                Ok(await Exercises.SetPublishedAsync(created.Value, true, V((await Exercises.GetAsync(created.Value)).RowVersion), _admin));
            }

            return created.Value;
        }

        private WorkoutPlanInput PlanForm(int days = 1, string version = null) => new WorkoutPlanInput { Name = "ZqPlan " + _key, Description = "Plan", Goal = WorkoutGoal.Strength, Difficulty = DifficultyLevel.Beginner, DurationWeeks = 4, DaysPerWeek = days, RowVersion = version };

        private async Task<string> PlanVersionAsync(int id, Actor actor) => V((await Plans.GetManageableAsync(id, actor)).RowVersion);

        private static PlanExerciseInput Row(int exerciseId, int day = 1) => new PlanExerciseInput { ExerciseId = exerciseId, DayNumber = day, Sets = 3, Reps = "8 - 12" };

        // ------------------------------------------------------------------ gyms

        [TestMethod]
        public async Task Gym_IsPublicOnlyWhileApproved()
        {
            var id = await GymAsync(ListingStatus.Pending);
            var slug = (await Gyms.GetOwnAsync(id, _owner)).Slug;
            var city = "Zq City " + _key;
            Assert.IsNull(await Gyms.GetPublicAsync(slug));
            Assert.AreEqual(0, (await Gyms.SearchPublicAsync(null, city, 1)).TotalCount);
            CollectionAssert.DoesNotContain((await Gyms.GetPublicCitiesAsync()).ToList(), city);

            await ReviewGymAsync(id, ListingStatus.Approved);
            Assert.IsNotNull(await Gyms.GetPublicAsync(slug));
            Assert.AreEqual(1, (await Gyms.SearchPublicAsync(_key, city, 1)).TotalCount);
            Assert.AreEqual(0, (await Gyms.SearchPublicAsync(_key, "Other city", 1)).TotalCount);
            CollectionAssert.Contains((await Gyms.GetPublicCitiesAsync()).ToList(), city);

            await ReviewGymAsync(id, ListingStatus.Suspended);
            Assert.IsNull(await Gyms.GetPublicAsync(slug));
        }

        [TestMethod]
        public async Task Search_ShowsLowestOfferedPrice_AndSurvivesHugePageNumbers()
        {
            var gym = await GymAsync();
            await PlanAsync(gym, "Yearly", 12, 9000m);
            var cheap = await PlanAsync(gym, "Monthly", 1, 900m);
            Assert.AreEqual(900m, (await Gyms.SearchPublicAsync(_key, null, 1)).Items.Single().PriceFrom);
            Ok(await Memberships.SetPlanActiveAsync(cheap, false, V(Plan(cheap).RowVersion), _owner));
            Assert.AreEqual(9000m, (await Gyms.SearchPublicAsync(_key, null, 1)).Items.Single().PriceFrom);
            Assert.AreEqual(0, (await Gyms.SearchPublicAsync(_key, null, int.MaxValue)).Items.Count);
        }

        [TestMethod]
        public async Task Gym_SameNameGetsItsOwnSlug_ButOwnerCannotRegisterTwice()
        {
            var id = await GymAsync(ListingStatus.Pending);
            Fails(OperationErrorKind.Validation, await Gyms.RegisterAsync(GymForm(), _owner));
            var second = await Gyms.RegisterAsync(GymForm(), _other);
            Ok(second);
            Assert.AreNotEqual((await Gyms.GetOwnAsync(id, _owner)).Slug, (await Gyms.GetOwnAsync(second.Value, _other)).Slug);
            Fails(OperationErrorKind.Forbidden, await Gyms.RegisterAsync(GymForm(), null));
        }

        [TestMethod]
        public async Task Gym_OnlyItsOwnerCanSeeOrEditIt_EvenAnAdminCannotEdit()
        {
            var id = await GymAsync();
            foreach (var stranger in new[] { _other, _admin })
            {
                Assert.IsNull(await Gyms.GetOwnAsync(id, stranger));
                Assert.IsNull(await Gyms.GetDashboardAsync(id, stranger));
                Fails(OperationErrorKind.NotFound, await Gyms.UpdateAsync(id, GymForm(), stranger));
                Fails(OperationErrorKind.NotFound, await Memberships.AddPlanAsync(id, new MembershipPlanInput { Name = "X", DurationMonths = 1, Price = 1 }, stranger));
            }

            Assert.IsNotNull(await Gyms.GetDashboardAsync(id, _owner));
        }

        [TestMethod]
        public async Task GymEdit_ReturnsToReviewOnlyWhenIdentityChanges_AndChecksRowVersion()
        {
            var id = await GymAsync();
            var version = V((await Gyms.GetOwnAsync(id, _owner)).RowVersion);
            var form = GymForm();
            form.OpeningHours = "6 to 22";
            form.RowVersion = version;
            Ok(await Gyms.UpdateAsync(id, form, _owner));
            Assert.AreEqual(ListingStatus.Approved, (await Gyms.GetOwnAsync(id, _owner)).Status);

            Fails(OperationErrorKind.Conflict, await Gyms.UpdateAsync(id, form, _owner)); // old version
            form.RowVersion = null;
            Fails(OperationErrorKind.Conflict, await Gyms.UpdateAsync(id, form, _owner)); // missing version

            form.Name = "ZqRenamed " + _key;
            form.RowVersion = V((await Gyms.GetOwnAsync(id, _owner)).RowVersion);
            Ok(await Gyms.UpdateAsync(id, form, _owner));
            Assert.AreEqual(ListingStatus.Pending, (await Gyms.GetOwnAsync(id, _owner)).Status);
        }

        [TestMethod]
        public async Task SuspendedGym_StaysSuspendedWhenItsOwnerEditsIt()
        {
            var id = await GymAsync(ListingStatus.Suspended);
            var form = GymForm("ZqOther " + _key);
            form.RowVersion = V((await Gyms.GetOwnAsync(id, _owner)).RowVersion);
            Ok(await Gyms.UpdateAsync(id, form, _owner));
            Assert.AreEqual(ListingStatus.Suspended, (await Gyms.GetOwnAsync(id, _owner)).Status);
        }

        [TestMethod]
        public async Task Review_IsAdminOnly_RecordsReviewer_AndNeedsAReasonToReject()
        {
            var id = await GymAsync(ListingStatus.Pending);
            var version = V((await Gyms.GetForReviewAsync(id)).RowVersion);
            Fails(OperationErrorKind.Forbidden, await Gyms.ReviewAsync(id, ListingStatus.Approved, null, version, _owner));
            Fails(OperationErrorKind.Validation, await Gyms.ReviewAsync(id, ListingStatus.Rejected, " ", version, _admin));
            Fails(OperationErrorKind.Validation, await Gyms.ReviewAsync(id, ListingStatus.Suspended, "Why", version, _admin));
            Ok(await Gyms.ReviewAsync(id, ListingStatus.Rejected, "Address is wrong", version, _admin));
            var gym = await Gyms.GetForReviewAsync(id);
            Assert.AreEqual(_admin.UserId, gym.ReviewedByUserId);
            Assert.IsNotNull(gym.ReviewedAtUtc);
            Fails(OperationErrorKind.Conflict, await Gyms.ReviewAsync(id, ListingStatus.Approved, null, version, _admin));
        }

        // ------------------------------------------------------------------ plans and memberships

        [TestMethod]
        public async Task Plan_ValidatesOnTheServer_AndNamesAreUniquePerGym()
        {
            var gym = await GymAsync();
            var plan = await PlanAsync(gym);
            Fails(OperationErrorKind.Validation, await Memberships.AddPlanAsync(gym, new MembershipPlanInput { Name = "monthly", DurationMonths = 1, Price = 1 }, _owner));
            Fails(OperationErrorKind.Validation, await Memberships.AddPlanAsync(gym, new MembershipPlanInput { Name = "Bad", DurationMonths = 1, Price = -1 }, _owner));
            Fails(OperationErrorKind.Validation, await Memberships.AddPlanAsync(gym, null, _owner));
            Fails(OperationErrorKind.NotFound, await Memberships.UpdatePlanAsync(plan, new MembershipPlanInput { Name = "X", DurationMonths = 1, Price = 1 }, _other));
            Fails(OperationErrorKind.Conflict, await Memberships.DeletePlanAsync(plan, null, _owner));
            Ok(await Memberships.DeletePlanAsync(plan, V(Plan(plan).RowVersion), _owner));
        }

        [TestMethod]
        public async Task Membership_RequestThenApproval_FixesPriceAndDates()
        {
            var gym = await GymAsync();
            var plan = await PlanAsync(gym, "Quarterly", 3, 4500m);
            Ok(await AskAsync(plan, _member));
            Fails(OperationErrorKind.Conflict, await AskAsync(plan, _member)); // one open request per gym

            // Price changes do not affect the request; duration cannot change while requests are open.
            Ok(await Memberships.UpdatePlanAsync(plan, new MembershipPlanInput { Name = "Quarterly", DurationMonths = 3, Price = 6000m, RowVersion = V(Plan(plan).RowVersion) }, _owner));
            Fails(OperationErrorKind.Conflict, await Memberships.UpdatePlanAsync(plan, new MembershipPlanInput { Name = "Quarterly", DurationMonths = 6, Price = 6000m, RowVersion = V(Plan(plan).RowVersion) }, _owner));

            var asked = Membership(_member.UserId);
            var start = MembershipRules.Today.AddDays(2);
            Fails(OperationErrorKind.NotFound, await Memberships.ApproveAsync(asked.Id, start, V(asked.RowVersion), _other));
            Fails(OperationErrorKind.NotFound, await Memberships.ApproveAsync(asked.Id, start, V(asked.RowVersion), _member));
            Fails(OperationErrorKind.Validation, await Memberships.ApproveAsync(asked.Id, MembershipRules.Today.AddDays(-1), V(asked.RowVersion), _owner));
            Ok(await Memberships.ApproveAsync(asked.Id, start, V(asked.RowVersion), _owner));

            var active = Membership(_member.UserId);
            Assert.AreEqual(MembershipStatus.Active, active.Status);
            Assert.AreEqual(4500m, active.AgreedPrice);
            Assert.AreEqual(start, active.StartsOn);
            Assert.AreEqual(start.AddMonths(3).AddDays(-1), active.EndsOn);
            Fails(OperationErrorKind.Conflict, await Memberships.ApproveAsync(asked.Id, start, V(asked.RowVersion), _owner));
            Fails(OperationErrorKind.Conflict, await Memberships.DeletePlanAsync(plan, V(Plan(plan).RowVersion), _owner));
            Fails(OperationErrorKind.Conflict, await AskAsync(plan, _member));

            Fails(OperationErrorKind.Validation, await Memberships.EndByOwnerAsync(active.Id, null, V(active.RowVersion), _owner));
            Ok(await Memberships.EndByOwnerAsync(active.Id, "Requested by member", V(active.RowVersion), _owner));
            Assert.AreEqual(MembershipStatus.Cancelled, Membership(_member.UserId).Status);
            Ok(await AskAsync(plan, _member));
        }

        [TestMethod]
        public async Task Membership_CannotBeRequestedForUnavailableOrChangedPlans()
        {
            var gym = await GymAsync(ListingStatus.Pending);
            var plan = await PlanAsync(gym);
            Fails(OperationErrorKind.NotFound, await AskAsync(plan, _member));
            await ReviewGymAsync(gym, ListingStatus.Approved);

            Fails(OperationErrorKind.Validation, await AskAsync(plan, _owner));
            Fails(OperationErrorKind.Forbidden, await AskAsync(plan, null));

            var seen = V(Plan(plan).RowVersion);
            Ok(await Memberships.UpdatePlanAsync(plan, new MembershipPlanInput { Name = "Monthly", DurationMonths = 1, Price = 9999m, RowVersion = seen }, _owner));
            Fails(OperationErrorKind.Conflict, await Memberships.RequestAsync(plan, seen, _member));

            Ok(await Memberships.SetPlanActiveAsync(plan, false, V(Plan(plan).RowVersion), _owner));
            Fails(OperationErrorKind.NotFound, await AskAsync(plan, _member));
        }

        [TestMethod]
        public async Task Membership_MemberWithdrawsOwnRequestOnly_AndExpiredOnesDoNotBlock()
        {
            var gym = await GymAsync();
            var plan = await PlanAsync(gym);
            Ok(await AskAsync(plan, _member));
            var asked = Membership(_member.UserId);
            Fails(OperationErrorKind.NotFound, await Memberships.WithdrawAsync(asked.Id, V(asked.RowVersion), _other));
            Ok(await Memberships.WithdrawAsync(asked.Id, V(asked.RowVersion), _member));

            _db.GymMemberships.Add(new GymMembership { GymMembershipPlanId = plan, MemberUserId = _member.UserId, Status = MembershipStatus.Active, StartsOn = MembershipRules.Today.AddDays(-40), EndsOn = MembershipRules.Today.AddDays(-1) });
            _db.SaveChanges();
            Ok(await AskAsync(plan, _member));

            var summary = (await Gyms.GetOwnedAsync(_owner)).Single();
            Assert.AreEqual(1, summary.OpenRequests);
            Assert.AreEqual(0, summary.CurrentMembers);
            Assert.AreEqual(1, summary.ActivePlans);
            Assert.AreEqual(3, (await Memberships.GetMineAsync(_member)).Count);
            Assert.AreEqual(0, (await Memberships.GetMineAsync(_other)).Count);
        }

        // ------------------------------------------------------------------ trainers

        [TestMethod]
        public async Task Trainer_IsPublicOnlyWhileApproved_AndClaimsAreReviewedAgain()
        {
            Ok(await Trainers.SaveMineAsync(TrainerForm(), _trainer));
            var trainer = await Trainers.GetMineAsync(_trainer);
            Assert.AreEqual(ListingStatus.Pending, trainer.Status);
            Assert.IsNull(await Trainers.GetPublicAsync(trainer.Slug));
            Assert.AreEqual(0, (await Trainers.SearchPublicAsync(_key, null, 1)).TotalCount);
            Fails(OperationErrorKind.Forbidden, await Trainers.ReviewAsync(trainer.Id, ListingStatus.Approved, null, V(trainer.RowVersion), _trainer));
            Fails(OperationErrorKind.Conflict, await Trainers.SaveMineAsync(TrainerForm(), _trainer)); // no version for an existing profile

            Ok(await Trainers.ReviewAsync(trainer.Id, ListingStatus.Approved, null, V(trainer.RowVersion), _admin));
            Assert.AreEqual(1, (await Trainers.SearchPublicAsync(_key, "Pune", 1)).TotalCount);

            var form = TrainerForm(V((await Trainers.GetMineAsync(_trainer)).RowVersion));
            form.Certifications = "New certificate";
            Ok(await Trainers.SaveMineAsync(form, _trainer));
            Assert.IsNull(await Trainers.GetPublicAsync(trainer.Slug));
        }

        [TestMethod]
        public async Task Trainer_CanOnlyChooseAPublicGym_AndItsOwnerCanRemoveThem()
        {
            var gym = await GymAsync(ListingStatus.Pending);
            var form = TrainerForm();
            form.GymId = gym;
            Fails(OperationErrorKind.Validation, await Trainers.SaveMineAsync(form, _trainer));
            await ReviewGymAsync(gym, ListingStatus.Approved);
            Ok(await Trainers.SaveMineAsync(form, _trainer));
            var trainer = await Trainers.GetMineAsync(_trainer);
            var gymSlug = (await Gyms.GetOwnAsync(gym, _owner)).Slug;
            Assert.AreEqual(0, (await Gyms.GetPublicAsync(gymSlug)).Trainers.Count, "Pending trainers must not show on a gym page.");

            Ok(await Trainers.ReviewAsync(trainer.Id, ListingStatus.Approved, null, V(trainer.RowVersion), _admin));
            Assert.AreEqual(1, (await Gyms.GetPublicAsync(gymSlug)).Trainers.Count);
            Assert.AreEqual(gym, (await Trainers.GetPublicAsync(trainer.Slug)).Gym.Id);
            await ReviewGymAsync(gym, ListingStatus.Suspended);
            Assert.IsNull((await Trainers.GetPublicAsync(trainer.Slug)).Gym);

            Fails(OperationErrorKind.NotFound, await Gyms.RemoveTrainerAsync(gym, trainer.Id, _other));
            Ok(await Gyms.RemoveTrainerAsync(gym, trainer.Id, _owner));
            Assert.IsNull((await Trainers.GetMineAsync(_trainer)).GymId);
        }

        // ------------------------------------------------------------------ exercises and workout plans

        [TestMethod]
        public async Task Exercise_IsAdminManaged_AndDraftsAreHidden()
        {
            var form = new ExerciseInput { Name = "ZqLift " + _key, Instructions = "Steps", PrimaryMuscleGroup = MuscleGroup.Back, Equipment = ExerciseEquipment.Barbell, Difficulty = DifficultyLevel.Advanced };
            Fails(OperationErrorKind.Forbidden, await Exercises.CreateAsync(form, _trainer));
            var created = await Exercises.CreateAsync(form, _admin);
            Ok(created);
            Fails(OperationErrorKind.Validation, await Exercises.CreateAsync(form, _admin));
            var exercise = await Exercises.GetAsync(created.Value);
            Assert.AreEqual(_admin.UserId, exercise.CreatedByUserId);
            Assert.IsNull(await Exercises.GetPublicAsync(exercise.Slug));
            Assert.AreEqual(0, (await Exercises.SearchAsync(new ExerciseCriteria { Query = _key })).TotalCount);
            Assert.AreEqual(1, (await Exercises.SearchAsync(new ExerciseCriteria { Query = _key }, false)).TotalCount);

            Fails(OperationErrorKind.Forbidden, await Exercises.SetPublishedAsync(exercise.Id, true, V(exercise.RowVersion), _trainer));
            Ok(await Exercises.SetPublishedAsync(exercise.Id, true, V(exercise.RowVersion), _admin));
            Fails(OperationErrorKind.Conflict, await Exercises.DeleteAsync(exercise.Id, V(exercise.RowVersion), _admin)); // old version
            Assert.AreEqual(1, (await Exercises.SearchAsync(new ExerciseCriteria { Query = _key, Muscle = MuscleGroup.Back, Equipment = ExerciseEquipment.Barbell, Difficulty = DifficultyLevel.Advanced })).TotalCount);
            Assert.AreEqual(0, (await Exercises.SearchAsync(new ExerciseCriteria { Query = _key, Muscle = MuscleGroup.Legs })).TotalCount);
        }

        [TestMethod]
        public async Task WorkoutPlan_BuildPublishAndProtect()
        {
            await ApprovedTrainerAsync();
            Fails(OperationErrorKind.Forbidden, await Plans.CreateAsync(PlanForm(), _member));
            var created = await Plans.CreateAsync(PlanForm(2), _trainer);
            Ok(created);
            var id = created.Value;
            var exercise = await ExerciseAsync();
            var draft = await ExerciseAsync(false);

            Assert.IsNull(await Plans.GetManageableAsync(id, _other));
            Fails(OperationErrorKind.NotFound, await Plans.AddExerciseAsync(id, Row(exercise), await PlanVersionAsync(id, _trainer), _other));
            Fails(OperationErrorKind.Validation, await Plans.AddExerciseAsync(id, Row(draft), await PlanVersionAsync(id, _trainer), _trainer));
            Fails(OperationErrorKind.Validation, await Plans.AddExerciseAsync(id, Row(exercise, 3), await PlanVersionAsync(id, _trainer), _trainer));

            var version = await PlanVersionAsync(id, _trainer);
            Ok(await Plans.AddExerciseAsync(id, Row(exercise), version, _trainer));
            Fails(OperationErrorKind.Conflict, await Plans.AddExerciseAsync(id, Row(exercise), version, _trainer)); // a double click adds one row
            Fails(OperationErrorKind.Validation, await Plans.SetPublishedAsync(id, true, await PlanVersionAsync(id, _trainer), _trainer)); // day 2 is empty
            Ok(await Plans.AddExerciseAsync(id, Row(exercise, 2), await PlanVersionAsync(id, _trainer), _trainer));
            Ok(await Plans.AddExerciseAsync(id, Row(exercise, 2), await PlanVersionAsync(id, _trainer), _trainer));
            Fails(OperationErrorKind.Validation, await Plans.UpdateAsync(id, PlanForm(1, await PlanVersionAsync(id, _trainer)), _trainer));

            var slug = (await Plans.GetManageableAsync(id, _trainer)).Slug;
            Assert.IsNull(await Plans.GetPublicAsync(slug));
            Ok(await Plans.SetPublishedAsync(id, true, await PlanVersionAsync(id, _trainer), _trainer));
            var shown = await Plans.GetPublicAsync(slug);
            Assert.AreEqual(3, shown.Exercises.Count);
            CollectionAssert.AreEqual(new[] { 1, 2 }, shown.Exercises.Where(e => e.DayNumber == 2).Select(e => e.SortOrder).OrderBy(o => o).ToArray());
            Assert.AreEqual("8-12", shown.Exercises.First().Reps);

            // A published plan and the exercises it uses are fixed.
            Fails(OperationErrorKind.Conflict, await Plans.AddExerciseAsync(id, Row(exercise), await PlanVersionAsync(id, _trainer), _trainer));
            Fails(OperationErrorKind.Conflict, await Plans.DeleteAsync(id, await PlanVersionAsync(id, _trainer), _trainer));
            var exerciseVersion = V((await Exercises.GetAsync(exercise)).RowVersion);
            Fails(OperationErrorKind.Conflict, await Exercises.SetPublishedAsync(exercise, false, exerciseVersion, _admin));
            Fails(OperationErrorKind.Conflict, await Exercises.DeleteAsync(exercise, exerciseVersion, _admin));

            Ok(await Plans.SetPublishedAsync(id, false, await PlanVersionAsync(id, _trainer), _trainer));
            var row = (await Plans.GetManageableAsync(id, _trainer)).Exercises.First();
            Ok(await Plans.RemoveExerciseAsync(id, row.Id, await PlanVersionAsync(id, _trainer), _trainer));
            Ok(await Plans.DeleteAsync(id, await PlanVersionAsync(id, _trainer), _trainer));
            Assert.IsFalse(_db.WorkoutPlanExercises.Any(e => e.WorkoutPlanId == id));
        }

        [TestMethod]
        public async Task WorkoutPlan_OfASuspendedTrainer_IsHidden_AndAdminPlansHaveNoTrainer()
        {
            var trainer = await ApprovedTrainerAsync();
            var exercise = await ExerciseAsync();
            var id = (await Plans.CreateAsync(PlanForm(), _trainer)).Value;
            Ok(await Plans.AddExerciseAsync(id, Row(exercise), await PlanVersionAsync(id, _admin), _admin)); // Admins manage every plan
            Ok(await Plans.SetPublishedAsync(id, true, await PlanVersionAsync(id, _trainer), _trainer));
            var slug = (await Plans.GetManageableAsync(id, _trainer)).Slug;
            Assert.AreEqual(1, (await Trainers.GetPublicAsync(trainer.Slug)).Plans.Count);
            Assert.AreEqual(1, (await Plans.SearchPublicAsync(new WorkoutPlanCriteria { Query = _key, Goal = WorkoutGoal.Strength })).TotalCount);

            Ok(await Trainers.ReviewAsync(trainer.Id, ListingStatus.Suspended, "Complaint", V(trainer.RowVersion), _admin));
            Assert.IsNull(await Plans.GetPublicAsync(slug));
            Assert.AreEqual(0, (await Plans.SearchPublicAsync(new WorkoutPlanCriteria { Query = _key })).TotalCount);
            Assert.IsNull(await Plans.GetManageableAsync(id, _trainer));
            Assert.IsFalse(await Plans.CanCreateAsync(_trainer));

            var adminPlan = await Plans.CreateAsync(PlanForm(), _admin);
            Ok(adminPlan);
            Assert.IsNull((await Plans.GetManageableAsync(adminPlan.Value, _admin)).TrainerId);
        }
    }
}
