using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Tracking;
using FitLife360.Services.Tracking;
using FitLife360.Services.Wellness;
using FitLife360.Web.Controllers;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class TrackingRulesTests
    {
        private static readonly DateTime Today = new DateTime(2027, 1, 10); // a Sunday

        private static string Errors(object input)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(input, new ValidationContext(input), results, true);
            return string.Join(" | ", results.Select(r => r.ErrorMessage));
        }

        private static FoodLogEntry Food(decimal grams, decimal? calories, decimal? protein = null, decimal? carbs = null, decimal? fat = null)
        {
            return new FoodLogEntry { Grams = grams, CaloriesPer100g = calories, ProteinPer100g = protein, CarbohydratePer100g = carbs, FatPer100g = fat };
        }

        private static TrackingDay Day(int offset, decimal? weight = null, int water = 0, int workouts = 0, params FoodLogEntry[] foods)
        {
            return new TrackingDay { Date = Today.AddDays(offset), WeightKg = weight, WaterMl = water, Workouts = workouts, WorkoutMinutes = workouts * 30, Nutrition = new NutritionTotals(foods) };
        }

        [TestMethod]
        public void Dates_AllowTodayAndTheLastFiveYears()
        {
            Assert.IsNull(TrackingRules.DateError(Today, Today));
            Assert.IsNotNull(TrackingRules.DateError(Today.AddDays(1), Today));
            Assert.IsNull(TrackingRules.DateError(Today.AddYears(-5), Today));
            Assert.IsNotNull(TrackingRules.DateError(Today.AddYears(-5).AddDays(-1), Today));
            Assert.AreEqual(Today, TrackingRules.DayOrToday(null, Today));
            Assert.AreEqual(Today, TrackingRules.DayOrToday(DateTime.MinValue, Today));
            Assert.AreEqual(Today, TrackingRules.DayOrToday(DateTime.MaxValue, Today));
            Assert.AreEqual(Today.AddDays(-1), TrackingRules.DayOrToday(Today.AddDays(-1).AddHours(9), Today));
        }

        [TestMethod]
        public void Weeks_StartOnMonday()
        {
            Assert.AreEqual(new DateTime(2027, 1, 4), TrackingRules.Monday(Today));
            Assert.AreEqual(new DateTime(2027, 1, 11), TrackingRules.Monday(new DateTime(2027, 1, 11)));
            Assert.AreEqual(new DateTime(2027, 1, 1), TrackingRules.MonthStart(Today));
        }

        [DataTestMethod]
        [DataRow(0, 2000, 0)]
        [DataRow(1999, 2000, 99)]
        [DataRow(2000, 2000, 100)]
        [DataRow(5000, 2000, 100)]
        [DataRow(100, 0, 0)]
        public void Percent_StaysBetween0And100(int value, int goal, int expected) => Assert.AreEqual(expected, TrackingRules.Percent(value, goal));

        [DataTestMethod]
        [DataRow(80, 75, 70, 50)]
        [DataRow(80, 82, 70, 0)]
        [DataRow(80, 68, 70, 100)]
        [DataRow(50, 55, 60, 50)]
        [DataRow(70, 70, 70, 100)]
        [DataRow(70, 72, 70, 0)]
        public void WeightPercent_WorksForLosingAndGaining(int start, int current, int target, int expected) => Assert.AreEqual(expected, TrackingRules.WeightPercent(start, current, target));

        [TestMethod]
        public void Bmi_MatchesTheCalculator()
        {
            Assert.AreEqual(22.9m, HealthCalculations.Bmi(70, 175));
            Assert.AreEqual(HealthCalculations.Estimate(BiologicalSex.Male, 30, 175, 70, ActivityLevel.Light).Bmi, HealthCalculations.Bmi(70, 175));
        }

        [TestMethod]
        public void Nutrition_ScalesByQuantity_AndNeverTreatsMissingAsZero()
        {
            var rice = Food(150, 130, 2.7m, 28.2m, 0.3m);
            Assert.AreEqual(195m, rice.Calories);
            Assert.AreEqual(4.05m, rice.Protein);

            var totals = new NutritionTotals(new[] { rice, Food(50, 200) });
            Assert.AreEqual(295m, totals.Calories);
            Assert.AreEqual(4.05m, totals.Protein);
            Assert.AreEqual(1, totals.IncompleteEntries);

            var unknown = new NutritionTotals(new[] { Food(50, null) });
            Assert.IsNull(unknown.Calories);
            Assert.IsNull(new NutritionTotals(new FoodLogEntry[0]).Calories);
        }

        [TestMethod]
        public void Report_AveragesOnlyRecordedDays_AndCountsGoalDays()
        {
            var report = new TrackingReport
            {
                Profile = new TrackingProfile { DailyCalories = 2000, DailyProteinGrams = 50, DailyWaterMl = 2000 },
                Days = new[]
                {
                    Day(0, 80, 2000, 2, Food(1000, 185, 5)),
                    Day(1),
                    Day(2, 79.5m, 1000, 1, Food(1000, 230, 4)),
                    Day(3, null, 0, 0, Food(1000, 170, 6))
                }
            };
            Assert.AreEqual(1950m, report.AverageCalories);
            Assert.AreEqual(1500m, report.AverageWaterMl);
            Assert.AreEqual(1, report.CalorieGoalDays, "Eating more or less than 10% off the goal does not count.");
            Assert.AreEqual(2, report.ProteinGoalDays);
            Assert.AreEqual(1, report.WaterGoalDays);
            Assert.AreEqual(3, report.Workouts);
            Assert.AreEqual(2, report.WorkoutDays);
            Assert.AreEqual(90, report.WorkoutMinutes);
            Assert.AreEqual(-0.5m, report.WeightChangeKg);
            Assert.IsNull(report.AverageFat);

            var charts = TrackingChartModel.For(report);
            Assert.IsNull(charts.Single(c => c.Title == "Calories").Values[1], "An empty day is a gap, not zero.");
            Assert.AreEqual(2000m, charts.Single(c => c.Title == "Water").Goal);

            report.Profile = new TrackingProfile();
            Assert.IsNull(report.WaterGoalDays);
        }

        [TestMethod]
        public void WorkoutTitle_PrefersTheOwnName()
        {
            var log = new WorkoutLog { PlanName = "Plan", ExerciseName = "Squat" };
            Assert.AreEqual("Plan – Squat", log.Title);
            log.PlanName = null;
            Assert.AreEqual("Squat", log.Title);
            log.Name = "Leg day";
            Assert.AreEqual("Leg day", log.Title);
        }

        [TestMethod]
        public void Inputs_RejectValuesOutsideTheLimits()
        {
            Assert.AreEqual("", Errors(new WeightInput { LoggedOn = Today, WeightKg = 70.5m }));
            StringAssert.Contains(Errors(new WeightInput { WeightKg = 29.9m }), "Weight must be between");
            StringAssert.Contains(Errors(new WeightInput { WeightKg = 70 }), "Enter a date.");
            StringAssert.Contains(Errors(new HeightInput { HeightCm = 90 }), "Height must be between");
            StringAssert.Contains(Errors(new WaterInput { LoggedOn = Today, AmountMl = 0 }), "between 50 and 3,000");
            StringAssert.Contains(Errors(new FoodLogInput { LoggedOn = Today, Meal = (MealType)9, Grams = 0 }), "Quantity must be between");
            StringAssert.Contains(Errors(new WorkoutLogInput { LoggedOn = Today, DurationMinutes = 601 }), "Duration must be between");
            Assert.AreEqual("", Errors(new GoalsInput()));
            StringAssert.Contains(Errors(new GoalsInput { DailyCalories = 800 }), "doctor");
            StringAssert.Contains(Errors(new GoalsInput { WeeklyWorkoutDays = 8 }), "between 1 and 7");
        }

        [TestMethod]
        public void Controllers_NeedLogin_AreNotCached_AndCheckEveryPost()
        {
            var controllers = new[] { typeof(TrackingController), typeof(WeightController), typeof(FoodDiaryController), typeof(WaterController), typeof(WorkoutLogController) };
            foreach (var controller in controllers)
            {
                var authorize = controller.GetCustomAttributes(typeof(FitLifeAuthorizeAttribute), true).Cast<FitLifeAuthorizeAttribute>().Single();
                Assert.AreEqual(string.Empty, authorize.Roles, "Tracking needs no role, and no role gets more access.");
                Assert.IsTrue(controller.GetCustomAttributes(typeof(System.Web.Mvc.OutputCacheAttribute), true).Cast<System.Web.Mvc.OutputCacheAttribute>().Single().NoStore);
                foreach (var post in controller.GetMethods().Where(m => m.IsDefined(typeof(System.Web.Mvc.HttpPostAttribute), true)))
                {
                    Assert.IsTrue(post.IsDefined(typeof(System.Web.Mvc.ValidateAntiForgeryTokenAttribute), true), controller.Name + "." + post.Name);
                }
            }
        }
    }
}
