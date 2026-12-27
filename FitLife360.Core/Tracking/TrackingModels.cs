using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Entities.Tracking;

namespace FitLife360.Core.Tracking
{
    /// <summary>Totals of a group of food entries. A total is null when no entry has the value.</summary>
    public class NutritionTotals
    {
        public NutritionTotals(IReadOnlyCollection<FoodLogEntry> entries)
        {
            Entries = entries.Count;
            Calories = Sum(entries, e => e.Calories);
            Protein = Sum(entries, e => e.Protein);
            Carbohydrate = Sum(entries, e => e.Carbohydrate);
            Fat = Sum(entries, e => e.Fat);
            IncompleteEntries = entries.Count(e => e.Calories == null || e.Protein == null || e.Carbohydrate == null || e.Fat == null);
        }

        public int Entries { get; }

        public decimal? Calories { get; }

        public decimal? Protein { get; }

        public decimal? Carbohydrate { get; }

        public decimal? Fat { get; }

        /// <summary>Entries whose source lacks at least one of the four values, so the totals are too low.</summary>
        public int IncompleteEntries { get; }

        private static decimal? Sum(IEnumerable<FoodLogEntry> entries, Func<FoodLogEntry, decimal?> value)
        {
            var known = entries.Select(value).Where(v => v.HasValue).ToList();
            return known.Count == 0 ? null : known.Sum();
        }
    }

    /// <summary>The verified values a new diary entry copies.</summary>
    public class TrackableFood
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string SourceShortName { get; set; }

        public decimal? CaloriesPer100g { get; set; }

        public decimal? ProteinPer100g { get; set; }

        public decimal? CarbohydratePer100g { get; set; }

        public decimal? FatPer100g { get; set; }
    }

    public class TrackingDay
    {
        public DateTime Date { get; set; }

        public decimal? WeightKg { get; set; }

        public NutritionTotals Nutrition { get; set; }

        /// <summary>0 when nothing was recorded.</summary>
        public int WaterMl { get; set; }

        public int Workouts { get; set; }

        public int WorkoutMinutes { get; set; }
    }

    /// <summary>Everything recorded between two days (both included), one item per day.</summary>
    public class TrackingReport
    {
        public DateTime From { get; set; }

        public DateTime To { get; set; }

        public TrackingProfile Profile { get; set; }

        public IReadOnlyList<TrackingDay> Days { get; set; }

        /// <summary>Averages count only days with something recorded; an empty day is unknown, not zero.</summary>
        public decimal? AverageCalories => Average(d => d.Nutrition.Calories);

        public decimal? AverageProtein => Average(d => d.Nutrition.Protein);

        public decimal? AverageCarbohydrate => Average(d => d.Nutrition.Carbohydrate);

        public decimal? AverageFat => Average(d => d.Nutrition.Fat);

        public decimal? AverageWaterMl => Average(d => d.WaterMl == 0 ? (decimal?)null : d.WaterMl);

        public int Workouts => Days.Sum(d => d.Workouts);

        public int WorkoutDays => Days.Count(d => d.Workouts > 0);

        public int WorkoutMinutes => Days.Sum(d => d.WorkoutMinutes);

        /// <summary>Last minus first weight in the period; null with fewer than two weights.</summary>
        public decimal? WeightChangeKg
        {
            get
            {
                var weights = Days.Where(d => d.WeightKg.HasValue).Select(d => d.WeightKg.Value).ToList();
                return weights.Count < 2 ? (decimal?)null : weights.Last() - weights.First();
            }
        }

        public int? ProteinGoalDays => GoalDays(Profile.DailyProteinGrams, d => d.Nutrition.Protein);

        public int? WaterGoalDays => GoalDays(Profile.DailyWaterMl, d => d.WaterMl);

        /// <summary>Days within 10% of the calorie goal; more is not better.</summary>
        public int? CalorieGoalDays => Profile.DailyCalories == null
            ? (int?)null
            : Days.Count(d => d.Nutrition.Calories.HasValue && Math.Abs(d.Nutrition.Calories.Value - Profile.DailyCalories.Value) <= Profile.DailyCalories.Value * 0.1m);

        private int? GoalDays(int? goal, Func<TrackingDay, decimal?> value) => goal == null ? (int?)null : Days.Count(d => value(d) >= goal);

        private decimal? Average(Func<TrackingDay, decimal?> value)
        {
            var known = Days.Select(value).Where(v => v.HasValue).ToList();
            return known.Count == 0 ? null : known.Average();
        }
    }

    public class TrackingDashboard
    {
        /// <summary>The charted period; its last day is today.</summary>
        public TrackingReport Period { get; set; }

        /// <summary>Monday to Sunday of the current week.</summary>
        public TrackingReport Week { get; set; }

        public TrackingDay Today { get; set; }

        public WeightEntry LatestWeight { get; set; }

        public decimal? Bmi { get; set; }

        /// <summary>0–100; null without a target or a weight.</summary>
        public int? WeightGoalPercent { get; set; }
    }

    public class FoodDiaryDay
    {
        public DateTime Date { get; set; }

        public TrackingProfile Profile { get; set; }

        public IReadOnlyList<FoodLogEntry> Entries { get; set; }

        public NutritionTotals Totals { get; set; }
    }

    public class WaterDay
    {
        public DateTime Date { get; set; }

        public TrackingProfile Profile { get; set; }

        public IReadOnlyList<WaterEntry> Entries { get; set; }

        public int TotalMl => Entries.Sum(e => e.AmountMl);
    }
}
