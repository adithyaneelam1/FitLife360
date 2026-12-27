using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Transactions;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Data
{
    /// <summary>Phase 2 (Fitness) tables. Every test runs in a transaction that is rolled back.</summary>
    [TestClass]
    [TestCategory("Integration")]
    public class FitnessSchemaIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _key;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _key = Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private T Add<T>(T entity) where T : class
        {
            _db.Set<T>().Add(entity);
            _db.SaveChanges();
            return entity;
        }

        private Gym NewGym(string slug = null) => new Gym { OwnerUserId = "owner-" + _key, Name = "ZqGym " + _key, Slug = slug ?? "zqgym-" + _key, AddressLine = "1 Test Road", City = "Hyderabad", State = "Telangana" };

        private Trainer NewTrainer(string slug) => new Trainer { UserId = "trainer-" + _key, DisplayName = "ZqTrainer", Slug = slug };

        private Exercise NewExercise() => new Exercise { Name = "ZqExercise " + _key, Slug = "zqexercise-" + _key, Instructions = "Test instructions." };

        private WorkoutPlan NewPlan(Exercise exercise, Trainer trainer = null)
        {
            var plan = new WorkoutPlan { Name = "ZqPlan", Slug = "zqplan-" + _key, Trainer = trainer, DurationWeeks = 4, DaysPerWeek = 3 };
            plan.Exercises.Add(new WorkoutPlanExercise { Exercise = exercise, DayNumber = 1, SortOrder = 1, Sets = 3, Reps = "8-12" });
            return plan;
        }

        private void AssertRejected(Action action) => Assert.ThrowsException<DbUpdateException>(action);

        [TestMethod]
        public void GymPlanAndMembership_RoundTrip_WithSafeDefaults()
        {
            var gym = Add(NewGym());
            var plan = Add(new GymMembershipPlan { GymId = gym.Id, Name = "Quarterly", DurationMonths = 3, Price = 4999.50m });
            var membership = Add(new GymMembership { GymMembershipPlanId = plan.Id, MemberUserId = "member-" + _key, AgreedPrice = plan.Price, StartsOn = new DateTime(2027, 1, 1), EndsOn = new DateTime(2027, 3, 31) });

            var saved = _db.GymMemberships.AsNoTracking().Include(m => m.Plan.Gym).Single(m => m.Id == membership.Id);
            Assert.AreEqual(4999.50m, saved.AgreedPrice);
            Assert.AreEqual(MembershipStatus.Requested, saved.Status);
            Assert.AreEqual(new DateTime(2027, 3, 31), saved.EndsOn);
            Assert.AreEqual(ListingStatus.Pending, saved.Plan.Gym.Status, "New gyms must not be public before review.");
            Assert.AreEqual(8, saved.RowVersion.Length);
        }

        [TestMethod]
        public void WorkoutPlan_RoundTrips_AndDeletesItsRowsButNotTheExercise()
        {
            var exercise = Add(NewExercise());
            var plan = Add(NewPlan(exercise, NewTrainer("zqtrainer-" + _key)));
            Assert.IsFalse(plan.IsPublished);
            Assert.AreEqual("8-12", _db.WorkoutPlanExercises.AsNoTracking().Single(e => e.WorkoutPlanId == plan.Id).Reps);

            _db.Database.ExecuteSqlCommand("DELETE FROM dbo.WorkoutPlans WHERE Id = @p0", plan.Id);
            Assert.IsFalse(_db.WorkoutPlanExercises.AsNoTracking().Any(e => e.WorkoutPlanId == plan.Id));
            Assert.IsTrue(_db.Exercises.AsNoTracking().Any(e => e.Id == exercise.Id));
        }

        [TestMethod]
        public void DuplicateGymSlug_IsRejected()
        {
            Add(NewGym());
            AssertRejected(() => Add(NewGym()));
        }

        [TestMethod]
        public void SecondTrainerProfileForOneUser_IsRejected()
        {
            Add(NewTrainer("zqtrainer-a-" + _key));
            AssertRejected(() => Add(NewTrainer("zqtrainer-b-" + _key)));
        }

        [TestMethod]
        public void PlanWithMemberships_CannotBeDeleted()
        {
            var plan = Add(new GymMembershipPlan { Gym = NewGym(), Name = "Monthly", DurationMonths = 1, Price = 1000m });
            Add(new GymMembership { GymMembershipPlanId = plan.Id, MemberUserId = "member-" + _key });
            Assert.ThrowsException<System.Data.SqlClient.SqlException>(() => _db.Database.ExecuteSqlCommand("DELETE FROM dbo.GymMembershipPlans WHERE Id = @p0", plan.Id));
        }

        [TestMethod]
        public void ExerciseUsedInAPlan_CannotBeDeleted()
        {
            var exercise = Add(NewExercise());
            Add(NewPlan(exercise));
            Assert.ThrowsException<System.Data.SqlClient.SqlException>(() => _db.Database.ExecuteSqlCommand("DELETE FROM dbo.Exercises WHERE Id = @p0", exercise.Id));
        }
    }
}
