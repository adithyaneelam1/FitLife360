using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Fitness;
using FitLife360.Services.Tracking;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// Personal tracking against SQL Server. Every test runs in a transaction that is rolled back, and
    /// the people are made-up user ids: no account is created.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public class TrackingServicesIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _key;
        private Actor _me, _other, _admin;

        private static DateTime Today => TrackingRules.Today;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _key = Guid.NewGuid().ToString("N").Substring(0, 8);
            _me = Person("me", RoleNames.Member);
            _other = Person("other", RoleNames.Member);
            _admin = Person("admin", RoleNames.Admin);
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private Actor Person(string name, params string[] roles) => new Actor(name + "-" + _key, name, roles);

        private WeightService Weights => new WeightService(_db);

        private WaterService Water => new WaterService(_db);

        private FoodDiaryService Diary => new FoodDiaryService(_db);

        private WorkoutLogService Workouts => new WorkoutLogService(_db);

        private TrackingProfileService Profiles => new TrackingProfileService(_db);

        private TrackingReportService Reports => new TrackingReportService(_db);

        private static string V(byte[] version) => version == null ? null : Convert.ToBase64String(version);

        private static void Ok(OperationResult result) => Assert.IsTrue(result.Succeeded, string.Join(" ", result.Errors));

        private static void Fails(OperationErrorKind kind, OperationResult result)
        {
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(kind, result.ErrorKind, string.Join(" ", result.Errors));
        }

        private static WeightInput Weight(decimal kg, int daysAgo = 0, string version = null) => new WeightInput { LoggedOn = Today.AddDays(-daysAgo), WeightKg = kg, RowVersion = version };

        private async Task<WeightEntry> LatestWeightAsync(Actor actor) => (await Weights.ListAsync(actor, 1)).Items.First();

        private Food AddFood(FoodStatus status = FoodStatus.Published, VerificationStatus verification = VerificationStatus.Verified, bool withFat = true)
        {
            var food = new Food { Name = "ZqFood " + Guid.NewGuid().ToString("N").Substring(0, 8), Status = status, FoodCategoryId = _db.FoodCategories.First(c => c.IsActive).Id };
            food.Slug = food.Name.ToLowerInvariant().Replace(' ', '-');
            var profile = new NutritionProfile { Food = food, SourceId = _db.Sources.First().Id, SourceReference = "test", IsPrimary = true, VerificationStatus = verification };
            Action<string, decimal> add = (code, amount) => profile.Values.Add(new NutrientValue { NutrientId = _db.Nutrients.Single(n => n.Code == code).Id, Amount = amount });
            add("ENERGY", 200);
            add("PROTEIN", 10);
            add("CARBOHYDRATE", 30);
            if (withFat)
            {
                add("FAT_TOTAL", 5);
            }

            food.NutritionProfiles.Add(profile);
            _db.Foods.Add(food);
            _db.SaveChanges();
            return food;
        }

        private static FoodLogInput Eat(int foodId, decimal grams = 150, string version = null) => new FoodLogInput { FoodId = foodId, LoggedOn = Today, Meal = MealType.Lunch, Grams = grams, RowVersion = version };

        private Exercise AddExercise(bool published = true)
        {
            var exercise = new Exercise { Name = "ZqExercise " + _key, Slug = "zqexercise-" + _key, Instructions = "Steps", IsPublished = published };
            _db.Exercises.Add(exercise);
            _db.SaveChanges();
            return exercise;
        }

        [TestMethod]
        public async Task Weight_AddEditDelete_OnePerDay()
        {
            Ok(await Weights.AddAsync(Weight(80, 1), _me));
            Fails(OperationErrorKind.Validation, await Weights.AddAsync(Weight(81, 1), _me));
            Fails(OperationErrorKind.Validation, await Weights.AddAsync(Weight(81, -1), _me));
            Fails(OperationErrorKind.Validation, await Weights.AddAsync(Weight(10), _me));
            Ok(await Weights.AddAsync(Weight(79.55m), _me));
            Ok(await Weights.AddAsync(Weight(60, 1), _other));

            var latest = await LatestWeightAsync(_me);
            Assert.AreEqual(79.55m, latest.WeightKg);
            CollectionAssert.AreEqual(new[] { 80m, 79.55m }, (await Weights.GetRecentAsync(_me)).Select(e => e.WeightKg).ToList());

            Fails(OperationErrorKind.Validation, await Weights.UpdateAsync(latest.Id, Weight(79, 1, V(latest.RowVersion)), _me));
            Ok(await Weights.UpdateAsync(latest.Id, Weight(79, 0, V(latest.RowVersion)), _me));
            Fails(OperationErrorKind.Conflict, await Weights.UpdateAsync(latest.Id, Weight(78, 0, V(latest.RowVersion)), _me));
            Ok(await Weights.DeleteAsync(latest.Id, V((await LatestWeightAsync(_me)).RowVersion), _me));
            Assert.AreEqual(1, (await Weights.ListAsync(_me, 1)).TotalCount);
        }

        [TestMethod]
        public async Task Records_AreInvisibleToEveryoneElse_IncludingAdmins()
        {
            var food = AddFood();
            Ok(await Weights.AddAsync(Weight(80), _me));
            Ok(await Water.AddAsync(new WaterInput { LoggedOn = Today, AmountMl = 500 }, _me));
            Ok(await Diary.AddAsync(Eat(food.Id), _me));
            Ok(await Workouts.AddAsync(new WorkoutLogInput { LoggedOn = Today, Name = "Walk", DurationMinutes = 30 }, _me));
            Ok(await Profiles.SaveHeightAsync(new HeightInput { HeightCm = 175 }, _me));
            var weight = await LatestWeightAsync(_me);
            var water = (await Water.GetDayAsync(Today, _me)).Entries.Single();
            var eaten = (await Diary.GetDayAsync(Today, _me)).Entries.Single();
            var workout = (await Workouts.ListAsync(_me, 1)).Items.Single();

            foreach (var actor in new[] { _other, _admin, null })
            {
                Assert.IsNull(await Weights.GetAsync(weight.Id, actor));
                Assert.IsNull(await Diary.GetAsync(eaten.Id, actor));
                Assert.IsNull(await Workouts.GetAsync(workout.Id, actor));
                Assert.AreEqual(0, (await Weights.ListAsync(actor, 1)).TotalCount);
                Assert.AreEqual(0, (await Weights.GetRecentAsync(actor)).Count);
                Assert.AreEqual(0, (await Workouts.ListAsync(actor, 1)).TotalCount);
                Assert.AreEqual(0, (await Water.GetDayAsync(Today, actor)).Entries.Count);
                Assert.AreEqual(0, (await Diary.GetDayAsync(Today, actor)).Entries.Count);
                Assert.IsNull((await Profiles.GetAsync(actor)).HeightCm);

                var dashboard = await Reports.GetDashboardAsync(7, actor);
                Assert.IsNull(dashboard.LatestWeight);
                Assert.AreEqual(0, dashboard.Today.WaterMl);
                Assert.AreEqual(0, dashboard.Today.Workouts);
                Assert.IsNull(dashboard.Today.Nutrition.Calories);

                Fails(OperationErrorKind.NotFound, await Weights.UpdateAsync(weight.Id, Weight(70, 0, V(weight.RowVersion)), actor));
                Fails(OperationErrorKind.NotFound, await Weights.DeleteAsync(weight.Id, V(weight.RowVersion), actor));
                Fails(OperationErrorKind.NotFound, await Water.DeleteAsync(water.Id, V(water.RowVersion), actor));
                Fails(OperationErrorKind.NotFound, await Diary.UpdateAsync(eaten.Id, Eat(food.Id, 1, V(eaten.RowVersion)), actor));
                Fails(OperationErrorKind.NotFound, await Diary.DeleteAsync(eaten.Id, V(eaten.RowVersion), actor));
                Fails(OperationErrorKind.NotFound, await Workouts.UpdateAsync(workout.Id, new WorkoutLogInput { LoggedOn = Today, Name = "X", DurationMinutes = 1, RowVersion = V(workout.RowVersion) }, actor));
                Fails(OperationErrorKind.NotFound, await Workouts.DeleteAsync(workout.Id, V(workout.RowVersion), actor));
            }

            Fails(OperationErrorKind.Forbidden, await Weights.AddAsync(Weight(80), null));
            Fails(OperationErrorKind.Forbidden, await Profiles.SaveGoalsAsync(new GoalsInput(), null));
            Assert.AreEqual(80m, (await LatestWeightAsync(_me)).WeightKg);
        }

        [TestMethod]
        public async Task Diary_AcceptsOnlyPublishedVerifiedFoods()
        {
            Fails(OperationErrorKind.NotFound, await Diary.AddAsync(Eat(AddFood(FoodStatus.Draft).Id), _me));
            Fails(OperationErrorKind.NotFound, await Diary.AddAsync(Eat(AddFood(FoodStatus.Archived).Id), _me));
            Fails(OperationErrorKind.NotFound, await Diary.AddAsync(Eat(AddFood(verification: VerificationStatus.Unverified).Id), _me));
            Fails(OperationErrorKind.NotFound, await Diary.AddAsync(Eat(-1), _me));
            Ok(await Diary.AddAsync(Eat(AddFood().Id), _me));
        }

        [TestMethod]
        public async Task Diary_CalculatesTotals_AndKeepsValuesWhenTheFoodChanges()
        {
            var food = AddFood();
            Ok(await Diary.AddAsync(Eat(food.Id), _me));
            Ok(await Diary.AddAsync(Eat(AddFood(withFat: false).Id, 100), _me));
            var totals = (await Diary.GetDayAsync(Today, _me)).Totals;
            Assert.AreEqual(500m, totals.Calories);
            Assert.AreEqual(25m, totals.Protein);
            Assert.AreEqual(75m, totals.Carbohydrate);
            Assert.AreEqual(7.5m, totals.Fat);
            Assert.AreEqual(1, totals.IncompleteEntries);

            _db.Database.ExecuteSqlCommand("UPDATE v SET Amount = 999 FROM dbo.NutrientValues v JOIN dbo.NutritionProfiles p ON p.Id = v.NutritionProfileId WHERE p.FoodId = @p0; UPDATE dbo.Foods SET Status = 2 WHERE Id = @p0", food.Id);
            var entry = (await Diary.GetDayAsync(Today, _me)).Entries.Single(e => e.FoodId == food.Id);
            Assert.AreEqual(300m, entry.Calories);
            Ok(await Diary.UpdateAsync(entry.Id, Eat(food.Id, 50, V(entry.RowVersion)), _me));
            entry = await Diary.GetAsync(entry.Id, _me);
            Assert.AreEqual(100m, entry.Calories, "Archived foods stay editable with the values recorded.");
            Ok(await Diary.DeleteAsync(entry.Id, V(entry.RowVersion), _me));
        }

        [TestMethod]
        public async Task Water_AddsUp_AndStopsAtTenLitres()
        {
            for (var i = 0; i < 3; i++)
            {
                Ok(await Water.AddAsync(new WaterInput { LoggedOn = Today, AmountMl = 3000 }, _me));
            }

            Fails(OperationErrorKind.Validation, await Water.AddAsync(new WaterInput { LoggedOn = Today, AmountMl = 1001 }, _me));
            Ok(await Water.AddAsync(new WaterInput { LoggedOn = Today, AmountMl = 1000 }, _me));
            var day = await Water.GetDayAsync(Today, _me);
            Assert.AreEqual(10000, day.TotalMl);
            Ok(await Water.DeleteAsync(day.Entries[0].Id, V(day.Entries[0].RowVersion), _me));
            Assert.AreEqual(7000, (await Water.GetDayAsync(Today, _me)).TotalMl);
            Assert.AreEqual(0, (await Water.GetDayAsync(Today.AddDays(-1), _me)).TotalMl);
        }

        [TestMethod]
        public async Task Workouts_LinkToPublicExercises_AndSurviveTheirDeletion()
        {
            Func<int?, string, string, WorkoutLogInput> form = (exercise, name, version) => new WorkoutLogInput { LoggedOn = Today, ExerciseId = exercise, Name = name, DurationMinutes = 30, RowVersion = version };
            var exerciseItem = AddExercise();
            Fails(OperationErrorKind.Validation, await Workouts.AddAsync(form(null, " ", null), _me));
            Fails(OperationErrorKind.Validation, await Workouts.AddAsync(form(-1, null, null), _me));
            Ok(await Workouts.AddAsync(form(exerciseItem.Id, null, null), _me));
            var log = (await Workouts.ListAsync(_me, 1)).Items.Single();
            Assert.AreEqual(exerciseItem.Name, log.Title);

            // Unpublished: the existing link stays, a new one is refused.
            exerciseItem.IsPublished = false;
            _db.SaveChanges();
            Ok(await Workouts.UpdateAsync(log.Id, form(exerciseItem.Id, null, V(log.RowVersion)), _me));
            Fails(OperationErrorKind.Validation, await Workouts.AddAsync(form(exerciseItem.Id, null, null), _me));

            // An Admin can still delete the exercise; the log keeps its name.
            var exercises = new ExerciseService(_db);
            Ok(await exercises.DeleteAsync(exerciseItem.Id, V((await exercises.GetAsync(exerciseItem.Id)).RowVersion), _admin));
            log = await Workouts.GetAsync(log.Id, _me);
            Assert.IsNull(log.ExerciseId);
            Assert.AreEqual(exerciseItem.Name, log.Title);
            Assert.AreEqual(1, (await Workouts.ListAsync(_me, 1)).TotalCount);
        }

        [TestMethod]
        public async Task Workouts_LinkToPublicPlans_AndSurviveTheirDeletion()
        {
            var plan = new WorkoutPlan { Name = "ZqPlan " + _key, Slug = "zqplan-" + _key, DurationWeeks = 1, DaysPerWeek = 1 };
            _db.WorkoutPlans.Add(plan);
            _db.SaveChanges();
            var form = new WorkoutLogInput { LoggedOn = Today, WorkoutPlanId = plan.Id, DurationMinutes = 45 };
            Fails(OperationErrorKind.Validation, await Workouts.AddAsync(form, _me));
            plan.IsPublished = true;
            _db.SaveChanges();
            Ok(await Workouts.AddAsync(form, _me));

            _db.Database.ExecuteSqlCommand("DELETE FROM dbo.WorkoutPlans WHERE Id = @p0", plan.Id);
            var log = (await Workouts.ListAsync(_me, 1)).Items.Single();
            Assert.IsNull(log.WorkoutPlanId);
            Assert.AreEqual(plan.Name, log.Title);
        }

        [TestMethod]
        public async Task Goals_SaveWithVersion_AndRefuseAnUnhealthyTarget()
        {
            Ok(await Weights.AddAsync(Weight(80), _me));
            Ok(await Profiles.SaveHeightAsync(new HeightInput { HeightCm = 175 }, _me));
            Fails(OperationErrorKind.Conflict, await Profiles.SaveGoalsAsync(new GoalsInput { DailyWaterMl = 2000 }, _me));

            var version = V((await Profiles.GetAsync(_me)).RowVersion);
            Fails(OperationErrorKind.Validation, await Profiles.SaveGoalsAsync(new GoalsInput { TargetWeightKg = 50, RowVersion = version }, _me));
            Ok(await Profiles.SaveGoalsAsync(new GoalsInput { TargetWeightKg = 70, DailyWaterMl = 2000, RowVersion = version }, _me));
            var profile = await Profiles.GetAsync(_me);
            Assert.AreEqual(80m, profile.StartWeightKg);
            Assert.AreEqual(175m, profile.HeightCm);

            // Changing another goal keeps the start; a new target restarts from the latest weight.
            Ok(await Weights.AddAsync(Weight(85, 3), _me));
            var latest = await LatestWeightAsync(_me);
            Ok(await Weights.UpdateAsync(latest.Id, Weight(75, 0, V(latest.RowVersion)), _me));
            Ok(await Profiles.SaveGoalsAsync(new GoalsInput { TargetWeightKg = 70, DailyWaterMl = 2500, RowVersion = V(profile.RowVersion) }, _me));
            Assert.AreEqual(50, (await Reports.GetDashboardAsync(7, _me)).WeightGoalPercent);
            profile = await Profiles.GetAsync(_me);
            Assert.AreEqual(80m, profile.StartWeightKg);
            Ok(await Profiles.SaveGoalsAsync(new GoalsInput { TargetWeightKg = 72, RowVersion = V(profile.RowVersion) }, _me));
            profile = await Profiles.GetAsync(_me);
            Assert.AreEqual(75m, profile.StartWeightKg);
            Assert.IsNull(profile.DailyWaterMl);
        }

        [TestMethod]
        public async Task UnderweightPerson_CanSetAGainGoalBelowTheHealthyRange()
        {
            Ok(await Weights.AddAsync(Weight(45), _me));
            Ok(await Profiles.SaveHeightAsync(new HeightInput { HeightCm = 175 }, _me));
            Ok(await Profiles.SaveGoalsAsync(new GoalsInput { TargetWeightKg = 50, RowVersion = V((await Profiles.GetAsync(_me)).RowVersion) }, _me));
        }

        [TestMethod]
        public async Task Dashboard_AndReport_ShowEveryDay()
        {
            Ok(await Weights.AddAsync(Weight(80, 40), _me));
            Ok(await Profiles.SaveHeightAsync(new HeightInput { HeightCm = 175 }, _me));
            Ok(await Diary.AddAsync(Eat(AddFood().Id, 100), _me));
            Ok(await Workouts.AddAsync(new WorkoutLogInput { LoggedOn = Today, Name = "Walk", DurationMinutes = 30 }, _me));
            Ok(await Workouts.AddAsync(new WorkoutLogInput { LoggedOn = Today, Name = "Yoga", DurationMinutes = 20 }, _me));

            var dashboard = await Reports.GetDashboardAsync(30, _me);
            Assert.AreEqual(30, dashboard.Period.Days.Count);
            Assert.AreEqual(Today, dashboard.Today.Date);
            Assert.AreEqual(200m, dashboard.Today.Nutrition.Calories);
            Assert.AreEqual(26.1m, dashboard.Bmi, "The latest weight counts even when it is older than the period.");
            Assert.AreEqual(1, dashboard.Week.WorkoutDays);
            Assert.AreEqual(50, dashboard.Week.WorkoutMinutes);
            Assert.IsNull(dashboard.WeightGoalPercent);

            var report = await Reports.GetAsync(Today.AddDays(-40), Today.AddDays(-34), _me);
            Assert.AreEqual(7, report.Days.Count);
            Assert.AreEqual(80m, report.Days[0].WeightKg);
            Assert.AreEqual(0, report.Workouts);
        }
    }
}
