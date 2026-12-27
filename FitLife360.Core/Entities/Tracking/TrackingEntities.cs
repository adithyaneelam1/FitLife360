using System;
using System.Linq;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Tracking
{
    // Private health records. Only the person in UserId may read or change them; Admins get no exception.

    public abstract class PrivateRecord : BaseEntity
    {
        /// <summary>AspNetUsers.Id of the owner (no FK, like the other modules).</summary>
        public string UserId { get; set; }

        public byte[] RowVersion { get; set; }
    }

    /// <summary>A person's own record for one day.</summary>
    public abstract class TrackingEntry : PrivateRecord
    {
        /// <summary>The day it belongs to, in India time; no time part.</summary>
        public DateTime LoggedOn { get; set; }
    }

    /// <summary>An amount of a food, eaten or planned. Null = not available, never zero.</summary>
    public interface IFoodPortion
    {
        decimal? Calories { get; }

        decimal? Protein { get; }

        decimal? Carbohydrate { get; }

        decimal? Fat { get; }
    }

    /// <summary>One weight per person per day. BMI is worked out from it and never stored.</summary>
    public class WeightEntry : TrackingEntry
    {
        public decimal WeightKg { get; set; }
    }

    public class WaterEntry : TrackingEntry
    {
        public int AmountMl { get; set; }
    }

    /// <summary>
    /// A food someone ate. The verified values per 100 g are copied when it is recorded, so later
    /// corrections or unpublishing in the encyclopedia never change the diary. Null = not available
    /// in the source, never zero.
    /// </summary>
    public class FoodLogEntry : TrackingEntry, IFoodPortion
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public string FoodName { get; set; }

        public MealType Meal { get; set; }

        public decimal Grams { get; set; }

        public decimal? CaloriesPer100g { get; set; }

        public decimal? ProteinPer100g { get; set; }

        public decimal? CarbohydratePer100g { get; set; }

        public decimal? FatPer100g { get; set; }

        public decimal? Calories => Amount(CaloriesPer100g);

        public decimal? Protein => Amount(ProteinPer100g);

        public decimal? Carbohydrate => Amount(CarbohydratePer100g);

        public decimal? Fat => Amount(FatPer100g);

        private decimal? Amount(decimal? per100Grams) => per100Grams * Grams / 100m;
    }

    /// <summary>
    /// A completed workout. The names are copied, so the log stays readable after a plan or exercise
    /// is renamed or deleted (the database then clears the link).
    /// </summary>
    public class WorkoutLog : TrackingEntry
    {
        public int? WorkoutPlanId { get; set; }

        public virtual WorkoutPlan WorkoutPlan { get; set; }

        public string PlanName { get; set; }

        public int? ExerciseId { get; set; }

        public virtual Exercise Exercise { get; set; }

        public string ExerciseName { get; set; }

        /// <summary>The person's own name for it; optional when a plan or exercise is chosen.</summary>
        public string Name { get; set; }

        public int DurationMinutes { get; set; }

        public string Notes { get; set; }

        public string Title => Name ?? string.Join(" – ", new[] { PlanName, ExerciseName }.Where(n => n != null));
    }

    /// <summary>Height and goals; one row per person. A null goal is not set.</summary>
    public class TrackingProfile : BaseEntity
    {
        public string UserId { get; set; }

        public decimal? HeightCm { get; set; }

        public decimal? TargetWeightKg { get; set; }

        /// <summary>The latest weight when the target was set: where progress is measured from.</summary>
        public decimal? StartWeightKg { get; set; }

        public int? DailyCalories { get; set; }

        public int? DailyProteinGrams { get; set; }

        public int? DailyWaterMl { get; set; }

        public int? WeeklyWorkoutDays { get; set; }

        public int? WeeklyWorkoutMinutes { get; set; }

        public byte[] RowVersion { get; set; }
    }
}
