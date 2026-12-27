using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Tracking;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// The last seven days of the person's own records as a few lines of text. Every number comes from
    /// the tracking service, and whether a goal was reached is stated too: small models compare numbers
    /// badly. Contains no name, id, workout name, note or food name.
    /// </summary>
    public class TrackingContextBuilder
    {
        private readonly FitLife360DbContext _db;

        public TrackingContextBuilder(FitLife360DbContext db)
        {
            _db = db;
        }

        public async Task<AiContext> BuildAsync(Actor actor)
        {
            return Describe(await new TrackingReportService(_db).GetDashboardAsync(7, actor));
        }

        public static AiContext Describe(TrackingDashboard data)
        {
            var period = data.Period;
            var goals = period.Profile;
            var range = Date(period.From) + " to " + Date(period.To);
            var used = new List<string>();
            var lines = new List<string> { "The person's own records, last 7 days (" + range + "):" };

            if (data.LatestWeight != null)
            {
                used.Add("weight");
                lines.Add("Latest weight: " + Number(data.LatestWeight.WeightKg, 1) + " kg on " + Date(data.LatestWeight.LoggedOn) + ".");
                if (period.WeightChangeKg.HasValue)
                {
                    lines.Add("Weight change in these 7 days: " + period.WeightChangeKg.Value.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + " kg.");
                }

                if (data.Bmi.HasValue)
                {
                    lines.Add("BMI: " + Number(data.Bmi.Value, 1) + ".");
                }
            }

            if (goals.TargetWeightKg.HasValue)
            {
                lines.Add("Target weight: " + Number(goals.TargetWeightKg.Value, 1) + " kg.");
            }

            var foodDays = period.Days.Count(d => d.Nutrition.Entries > 0);
            if (foodDays > 0)
            {
                used.Add("food diary");
                lines.Add("Food recorded on " + foodDays + " of 7 days. Average on those days: " + Average(period.AverageCalories, "kcal") + ", " + Average(period.AverageProtein, "g protein") + ".");
                if (period.Days.Any(d => d.Nutrition.IncompleteEntries > 0))
                {
                    lines.Add("Some foods lack values, so the real food totals are higher.");
                }
            }

            Goal(lines, "Daily calorie goal", goals.DailyCalories, "kcal", "Within 10% of it", period.CalorieGoalDays);
            Goal(lines, "Daily protein goal", goals.DailyProteinGrams, "g", "Goal reached", period.ProteinGoalDays);

            var waterDays = period.Days.Count(d => d.WaterMl > 0);
            if (waterDays > 0)
            {
                used.Add("water");
                lines.Add("Water recorded on " + waterDays + " of 7 days. Average on those days: " + Average(period.AverageWaterMl, "ml") + ".");
            }

            Goal(lines, "Daily water goal", goals.DailyWaterMl, "ml", "Goal reached", period.WaterGoalDays);

            if (period.Workouts > 0)
            {
                used.Add("workouts");
                lines.Add("Workouts: " + period.Workouts + " on " + period.WorkoutDays + " of 7 days, " + period.WorkoutMinutes + " minutes in total.");
            }

            Weekly(lines, "days with exercise", goals.WeeklyWorkoutDays, period.WorkoutDays);
            Weekly(lines, "minutes of exercise", goals.WeeklyWorkoutMinutes, period.WorkoutMinutes);

            var missing = new[] { "weight", "food diary", "water", "workouts" }.Except(used).ToList();
            if (missing.Count > 0)
            {
                lines.Add("Nothing recorded for: " + string.Join(", ", missing) + ". That means unknown, not zero.");
            }

            return new AiContext
            {
                Text = string.Join("\n", lines),
                UsedLabel = used.Count == 0 ? "No records found for " + range + "." : "Used your " + Join(used) + ", " + range + ".",
                IsPersonal = true
            };
        }

        private static void Goal(ICollection<string> lines, string name, int? goal, string unit, string result, int? days)
        {
            if (goal.HasValue)
            {
                lines.Add(name + ": " + goal + " " + unit + ". " + result + " on " + days + " of 7 days.");
            }
        }

        private static void Weekly(ICollection<string> lines, string what, int? goal, int actual)
        {
            if (goal.HasValue)
            {
                lines.Add("Weekly goal of " + goal + " " + what + ": " + (actual >= goal ? "reached" : "not reached") + ", with " + actual + ".");
            }
        }

        private static string Join(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names.Last();

        private static string Average(decimal? value, string unit) => (value.HasValue ? Number(value.Value, 0) : "unknown") + " " + unit;

        private static string Number(decimal value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero).ToString(decimals == 0 ? "0" : "0.#", CultureInfo.InvariantCulture);

        private static string Date(DateTime date) => date.ToString("d MMM", CultureInfo.InvariantCulture);
    }
}
