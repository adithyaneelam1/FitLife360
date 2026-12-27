using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Diet
{
    // Checked twice from one definition, like the other inputs: by MVC and by the services.

    public class DietPreferencesInput
    {
        [Required(ErrorMessage = "Choose what you eat."), EnumDataType(typeof(DietType))]
        [Display(Name = "What do you eat?")]
        public DietType? Diet { get; set; }

        public IList<Allergens> Allergens { get; set; } = new List<Allergens>();

        /// <summary>The foods that stay left out.</summary>
        public IList<int> LeftOutFoodIds { get; set; } = new List<int>();

        [Display(Name = "Leave out another food")]
        public int? NewLeftOutFoodId { get; set; }

        public string RowVersion { get; set; }
    }

    public class MealPlanInput
    {
        [Required, Range(1, 7, ErrorMessage = "Choose one day or one week.")]
        [Display(Name = "Plan for")]
        public int? Days { get; set; }

        [Required(ErrorMessage = "Enter the first day.")]
        [Display(Name = "First day")]
        public DateTime? StartsOn { get; set; }

        [Required(ErrorMessage = "Enter your calories a day."), Range(1200, 6000, ErrorMessage = "Calories must be between 1,200 and 6,000 kcal a day. Eating less needs a doctor's supervision.")]
        [Display(Name = "Calories a day (kcal)")]
        public int? DailyCalories { get; set; }

        [Range(20, 400, ErrorMessage = "Protein must be between 20 and 400 g a day.")]
        [Display(Name = "Protein a day (g)")]
        public int? DailyProteinGrams { get; set; }

        [Range(100, 900, ErrorMessage = "Carbohydrate must be between 100 and 900 g a day.")]
        [Display(Name = "Carbohydrate a day (g)")]
        public int? DailyCarbohydrateGrams { get; set; }

        [Range(20, 300, ErrorMessage = "Fat must be between 20 and 300 g a day.")]
        [Display(Name = "Fat a day (g)")]
        public int? DailyFatGrams { get; set; }

        /// <summary>Adult, not pregnant or breastfeeding, no condition that affects eating. Asked each time and never stored.</summary>
        public bool IsHealthyAdult { get; set; }
    }

    public class MealPlanDetailsInput
    {
        [Required(ErrorMessage = "Enter a name."), StringLength(100)]
        public string Name { get; set; }

        [Required(ErrorMessage = "Enter the first day.")]
        [Display(Name = "First day")]
        public DateTime? StartsOn { get; set; }

        public string RowVersion { get; set; }
    }

    /// <summary>One meal of one day in a plan, and the version of the plan it was opened with.</summary>
    public class PlanMealInput
    {
        public int Day { get; set; }

        [EnumDataType(typeof(MealType))]
        public MealType Meal { get; set; }

        public string RowVersion { get; set; }
    }

    public class PlanFoodInput : PlanMealInput
    {
        [Required(ErrorMessage = "Choose a food.")]
        [Display(Name = "Food")]
        public int? FoodId { get; set; }

        [Required, Range(1, 2000.0, ErrorMessage = "Quantity must be between 1 and 2,000 g.")]
        [Display(Name = "Quantity (g)")]
        public decimal? Grams { get; set; }
    }

    public class FoodDietInput
    {
        [Required(ErrorMessage = "Choose the origin."), EnumDataType(typeof(FoodOrigin))]
        public FoodOrigin? Origin { get; set; }

        public IList<Allergens> Allergens { get; set; } = new List<Allergens>();

        [Required(ErrorMessage = "Say what this is based on."), StringLength(500)]
        [Display(Name = "Based on")]
        public string Basis { get; set; }

        public string RowVersion { get; set; }
    }
}
