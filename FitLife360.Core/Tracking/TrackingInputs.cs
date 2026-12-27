using System;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Tracking
{
    // Checked twice from one definition, like the fitness inputs: by MVC and by the services.

    public abstract class TrackingInput
    {
        [Required(ErrorMessage = "Enter a date.")]
        [Display(Name = "Date")]
        public DateTime? LoggedOn { get; set; }

        public string RowVersion { get; set; }
    }

    public class WeightInput : TrackingInput
    {
        [Required, Range(30, 300.0, ErrorMessage = "Weight must be between 30 and 300 kg.")]
        [Display(Name = "Weight (kg)")]
        public decimal? WeightKg { get; set; }
    }

    public class WaterInput : TrackingInput
    {
        [Required, Range(50, 3000, ErrorMessage = "Enter between 50 and 3,000 ml at a time.")]
        [Display(Name = "Amount (ml)")]
        public int? AmountMl { get; set; }
    }

    public class FoodLogInput : TrackingInput
    {
        /// <summary>Fixed once the entry is saved.</summary>
        public int FoodId { get; set; }

        [Required, EnumDataType(typeof(MealType))]
        public MealType? Meal { get; set; }

        [Required, Range(1, 5000.0, ErrorMessage = "Quantity must be between 1 and 5,000 g.")]
        [Display(Name = "Quantity (g)")]
        public decimal? Grams { get; set; }
    }

    public class WorkoutLogInput : TrackingInput
    {
        [Display(Name = "Workout plan")]
        public int? WorkoutPlanId { get; set; }

        [Display(Name = "Exercise")]
        public int? ExerciseId { get; set; }

        [StringLength(150)]
        [Display(Name = "Your own name")]
        public string Name { get; set; }

        [Required, Range(1, 600, ErrorMessage = "Duration must be between 1 and 600 minutes.")]
        [Display(Name = "Duration (minutes)")]
        public int? DurationMinutes { get; set; }

        [StringLength(1000)]
        public string Notes { get; set; }
    }

    public class HeightInput
    {
        [Required, Range(120, 230.0, ErrorMessage = "Height must be between 120 and 230 cm.")]
        [Display(Name = "Height (cm)")]
        public decimal? HeightCm { get; set; }

        public string RowVersion { get; set; }
    }

    /// <summary>An empty goal is removed.</summary>
    public class GoalsInput
    {
        [Range(30, 300.0, ErrorMessage = "Target weight must be between 30 and 300 kg.")]
        [Display(Name = "Target weight (kg)")]
        public decimal? TargetWeightKg { get; set; }

        [Range(1200, 6000, ErrorMessage = "Calories must be between 1,200 and 6,000 kcal a day. Eating less needs a doctor's supervision.")]
        [Display(Name = "Calories a day (kcal)")]
        public int? DailyCalories { get; set; }

        [Range(20, 400, ErrorMessage = "Protein must be between 20 and 400 g a day.")]
        [Display(Name = "Protein a day (g)")]
        public int? DailyProteinGrams { get; set; }

        [Range(500, 6000, ErrorMessage = "Water must be between 500 and 6,000 ml a day.")]
        [Display(Name = "Water a day (ml)")]
        public int? DailyWaterMl { get; set; }

        [Range(1, 7, ErrorMessage = "Workout days must be between 1 and 7 a week.")]
        [Display(Name = "Workout days a week")]
        public int? WeeklyWorkoutDays { get; set; }

        [Range(10, 2000, ErrorMessage = "Workout minutes must be between 10 and 2,000 a week.")]
        [Display(Name = "Workout minutes a week")]
        public int? WeeklyWorkoutMinutes { get; set; }

        public string RowVersion { get; set; }
    }
}
