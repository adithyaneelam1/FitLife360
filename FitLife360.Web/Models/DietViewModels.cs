using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Enums;
using FitLife360.Services.Ai;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Models
{
    public static class DietText
    {
        /// <summary>"At least 48 g" when a food has no value; never zero for a missing one.</summary>
        public static string Sum(NutrientSum sum, string unit)
        {
            return sum.Foods == 0 ? "–" : (sum.Missing > 0 && sum.Amount.HasValue ? "At least " : string.Empty) + FitnessHtmlExtensions.Amount(sum.Amount, unit);
        }

        /// <summary>"+130 kcal" or "−8 g".</summary>
        public static string Difference(decimal? value, string unit)
        {
            return value == null ? "Not available" : (value > 0 ? "+" : value < 0 ? "−" : string.Empty) + FitnessHtmlExtensions.Amount(System.Math.Abs(value.Value), unit);
        }

        public static string State(PreparationState state) => FoodFacts.StateOf(state);

        /// <summary>For the shopping list: "420 g" or "1.15 kg".</summary>
        public static string Weight(decimal grams) => grams < 1000 ? FitnessHtmlExtensions.Amount(grams, "g") : (grams / 1000).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " kg";
    }

    public class DietPreferencesViewModel
    {
        public DietPreferencesInput Input { get; set; }

        /// <summary>All public foods, for the list of foods to leave out.</summary>
        public IReadOnlyList<PlannerFood> Foods { get; set; }

        /// <summary>Foods left out now, by id; also those that are no longer public.</summary>
        public IReadOnlyDictionary<int, string> LeftOut { get; set; }
    }

    public class MealPlanFormViewModel
    {
        public MealPlanInput Input { get; set; }

        public DietPreferences Preferences { get; set; }

        public FoodChoice Choice { get; set; }
    }

    public class MealPlanEditViewModel
    {
        public MealPlan Plan { get; set; }

        public MealPlanDetailsInput Input { get; set; }
    }

    /// <summary>One day of a plan.</summary>
    public class MealPlanDayViewModel
    {
        public MealPlanView View { get; set; }

        public int Day { get; set; }

        public MealPlan Plan => View.Plan;
    }

    /// <summary>One meal of one day: replacing it, or adding a food to it.</summary>
    public class PlanMealViewModel : MealPlanDayViewModel
    {
        public MealType Meal { get; set; }

        public IReadOnlyList<MealOptionViewModel> Options { get; set; }

        public FoodChoice Choice { get; set; }

        public PlanFoodInput Input { get; set; }
    }

    public class MealOptionViewModel
    {
        public MealPlan Plan { get; set; }

        public int Day { get; set; }

        public MealType Meal { get; set; }

        public IReadOnlyList<PlannedFood> Foods { get; set; }

        public bool IsAi { get; set; }
    }

    public class PlanItemViewModel : MealPlanDayViewModel
    {
        public MealPlanItem Item { get; set; }

        public PlanFoodInput Input { get; set; }

        public IReadOnlyList<PlannedFood> Alternatives { get; set; }

        public bool IsLeftOut => View.Preferences.LeftOutFoods.Any(f => f.FoodId == Item.FoodId);
    }
}
