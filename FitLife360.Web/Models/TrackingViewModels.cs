using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Mvc;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Foods;
using FitLife360.Core.Tracking;

namespace FitLife360.Web.Models
{
    /// <summary>One measure over time. A null value is a gap: nothing was recorded that day.</summary>
    public class TrackingChartModel
    {
        public string Id { get; set; }

        public string Title { get; set; }

        /// <summary>"line" or "bar".</summary>
        public string Type { get; set; } = "bar";

        public string Unit { get; set; }

        public IReadOnlyList<string> Labels { get; set; }

        public IReadOnlyList<decimal?> Values { get; set; }

        /// <summary>Drawn as a dashed line when set.</summary>
        public decimal? Goal { get; set; }

        public string GoalName { get; set; } = "Goal";

        public bool IsEmpty => Values.All(v => v == null);

        private static TrackingChartModel PerDay(TrackingReport report, string id, string title, string unit, Func<TrackingDay, decimal?> value, decimal? goal = null)
        {
            var format = report.Days.Count <= 7 ? "ddd d" : "d MMM";
            return new TrackingChartModel
            {
                Id = id,
                Title = title,
                Unit = unit,
                Goal = goal,
                Labels = report.Days.Select(d => d.Date.ToString(format, CultureInfo.InvariantCulture)).ToList(),
                Values = report.Days.Select(value).ToList()
            };
        }

        /// <summary>The charts shared by the dashboard and the reports.</summary>
        public static IReadOnlyList<TrackingChartModel> For(TrackingReport report)
        {
            var weight = PerDay(report, "chart-weight", "Weight", "kg", d => d.WeightKg, report.Profile.TargetWeightKg);
            weight.Type = "line";
            weight.GoalName = "Target";
            return new[]
            {
                weight,
                PerDay(report, "chart-calories", "Calories", "kcal", d => Round(d.Nutrition.Calories), report.Profile.DailyCalories),
                PerDay(report, "chart-protein", "Protein", "g", d => Round(d.Nutrition.Protein), report.Profile.DailyProteinGrams),
                PerDay(report, "chart-water", "Water", "ml", d => d.WaterMl == 0 ? (decimal?)null : d.WaterMl, report.Profile.DailyWaterMl),
                PerDay(report, "chart-workouts", "Workouts", "min", d => d.Workouts == 0 ? (decimal?)null : d.WorkoutMinutes)
            };
        }

        /// <summary>Weights or BMIs at their own dates, oldest first.</summary>
        public static TrackingChartModel Line(string id, string title, string unit, IEnumerable<KeyValuePair<DateTime, decimal>> points, decimal? goal = null)
        {
            var list = points.ToList();
            return new TrackingChartModel
            {
                Id = id,
                Title = title,
                Type = "line",
                Unit = unit,
                Goal = goal,
                GoalName = "Target",
                Labels = list.Select(p => p.Key.ToString("d MMM yy", CultureInfo.InvariantCulture)).ToList(),
                Values = list.Select(p => (decimal?)p.Value).ToList()
            };
        }

        private static decimal? Round(decimal? value) => value.HasValue ? decimal.Round(value.Value, 1) : (decimal?)null;
    }

    public class GoalBarModel
    {
        public string Name { get; set; }

        /// <summary>For example "1,250 kcal".</summary>
        public string Value { get; set; }

        /// <summary>For example "of 2,000 kcal"; or what to do when there is no goal.</summary>
        public string Detail { get; set; }

        /// <summary>Null hides the bar.</summary>
        public int? Percent { get; set; }

        public string Url { get; set; }
    }

    public class DayPickerModel
    {
        public DateTime Date { get; set; }

        public DateTime Today { get; set; }
    }

    /// <summary>A delete button that asks first.</summary>
    public class DeleteRecordModel
    {
        public string Message { get; set; }

        public string ActionUrl { get; set; }
    }

    public class TrackingDashboardViewModel
    {
        public bool IsMonth { get; set; }

        public TrackingDashboard Data { get; set; }
    }

    public class TrackingReportViewModel
    {
        public bool IsMonth { get; set; }

        public TrackingReport Report { get; set; }

        public DateTime Previous { get; set; }

        /// <summary>Null when the next period is in the future.</summary>
        public DateTime? Next { get; set; }
    }

    public class GoalsViewModel
    {
        public TrackingProfile Profile { get; set; }

        public GoalsInput Input { get; set; }
    }

    public class WeightIndexViewModel
    {
        public WeightInput Input { get; set; }

        public TrackingProfile Profile { get; set; }

        public PagedResult<WeightEntry> Results { get; set; }

        public IReadOnlyList<WeightEntry> Recent { get; set; }
    }

    public class WeightEditViewModel
    {
        public WeightEntry Entry { get; set; }

        public WeightInput Input { get; set; }
    }

    public class BmiViewModel
    {
        public HeightInput Input { get; set; }

        public TrackingProfile Profile { get; set; }

        public PagedResult<WeightEntry> Results { get; set; }

        public IReadOnlyList<WeightEntry> Recent { get; set; }
    }

    public class FoodAddViewModel
    {
        public DateTime Date { get; set; }

        public FitLife360.Core.Enums.MealType Meal { get; set; }

        public FoodSearchResult Results { get; set; }
    }

    public class FoodEntryViewModel
    {
        /// <summary>Null when a new entry is added.</summary>
        public FoodLogEntry Entry { get; set; }

        public TrackableFood Food { get; set; }

        public FoodLogInput Input { get; set; }
    }

    public class WaterViewModel
    {
        public WaterDay Day { get; set; }

        public WaterInput Input { get; set; }
    }

    public class WorkoutLogFormViewModel
    {
        /// <summary>Null when a new workout is added.</summary>
        public WorkoutLog Log { get; set; }

        public WorkoutLogInput Input { get; set; }

        public IReadOnlyList<SelectListItem> Plans { get; set; }

        public IReadOnlyList<SelectListItem> Exercises { get; set; }
    }
}
