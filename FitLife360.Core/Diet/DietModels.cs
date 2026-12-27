using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Tracking;

namespace FitLife360.Core.Diet
{
    /// <summary>A public food with its verified values, as the planner uses it.</summary>
    public class PlannerFood : TrackableFood
    {
        public string CategoryName { get; set; }

        public string CategorySlug { get; set; }

        public PreparationState PreparationState { get; set; }

        /// <summary>Null when no Admin has confirmed the origin and allergens.</summary>
        public FoodOrigin? Origin { get; set; }

        public Allergens? Allergens { get; set; }
    }

    /// <summary>What a day should come to. Only calories are always set.</summary>
    public class PlanGoals
    {
        public int Calories { get; set; }

        public int? Protein { get; set; }

        public int? Carbohydrate { get; set; }

        public int? Fat { get; set; }

        public static PlanGoals Of(MealPlan plan) => new PlanGoals { Calories = plan.DailyCalories, Protein = plan.DailyProteinGrams, Carbohydrate = plan.DailyCarbohydrateGrams, Fat = plan.DailyFatGrams };
    }

    /// <summary>A food with the amount the planner worked out.</summary>
    public class PlannedFood : IFoodPortion
    {
        public PlannedFood(PlannerFood food, decimal grams, MealType meal, int day = 0)
        {
            Food = food;
            Grams = grams;
            Meal = meal;
            Day = day;
        }

        public PlannerFood Food { get; }

        public decimal Grams { get; }

        public MealType Meal { get; }

        public int Day { get; }

        public decimal? Calories => Food.CaloriesPer100g * Grams / 100m;

        public decimal? Protein => Food.ProteinPer100g * Grams / 100m;

        public decimal? Carbohydrate => Food.CarbohydratePer100g * Grams / 100m;

        public decimal? Fat => Food.FatPer100g * Grams / 100m;
    }

    /// <summary>A sum that knows how many of its foods have no value.</summary>
    public struct NutrientSum
    {
        public NutrientSum(IEnumerable<decimal?> values)
        {
            var list = values.ToList();
            Foods = list.Count;
            Missing = list.Count(v => v == null);
            Amount = Missing == Foods ? (decimal?)null : list.Sum();
        }

        public int Foods { get; }

        /// <summary>Foods without this value. When above zero, the amount is only a minimum.</summary>
        public int Missing { get; }

        /// <summary>Null when no food has the value, and when there are no foods.</summary>
        public decimal? Amount { get; }

        public bool IsComplete => Foods > 0 && Missing == 0;
    }

    /// <summary>The four values that plans and the food diary both have.</summary>
    public sealed class PlanNutrient
    {
        public static readonly PlanNutrient Calories = new PlanNutrient("Calories", "kcal", p => p.Calories, g => g.Calories);

        public static readonly PlanNutrient Protein = new PlanNutrient("Protein", "g", p => p.Protein, g => g.Protein);

        public static readonly PlanNutrient Carbohydrate = new PlanNutrient("Carbohydrate", "g", p => p.Carbohydrate, g => g.Carbohydrate);

        public static readonly PlanNutrient Fat = new PlanNutrient("Fat", "g", p => p.Fat, g => g.Fat);

        public static readonly IReadOnlyList<PlanNutrient> All = new[] { Calories, Protein, Carbohydrate, Fat };

        private readonly Func<IFoodPortion, decimal?> _value;
        private readonly Func<PlanGoals, int?> _goal;

        private PlanNutrient(string name, string unit, Func<IFoodPortion, decimal?> value, Func<PlanGoals, int?> goal)
        {
            Name = name;
            Unit = unit;
            _value = value;
            _goal = goal;
        }

        public string Name { get; }

        public string Unit { get; }

        public int? GoalIn(PlanGoals goals) => _goal(goals);

        public NutrientSum SumOf(IEnumerable<IFoodPortion> foods) => new NutrientSum(foods.Select(_value));
    }

    /// <summary>A plan, the person's present choices, and what in the plan no longer fits them.</summary>
    public class MealPlanView
    {
        public MealPlan Plan { get; set; }

        public DietPreferences Preferences { get; set; }

        /// <summary>By plan item id: why the food should be replaced.</summary>
        public IReadOnlyDictionary<int, string> Problems { get; set; } = new Dictionary<int, string>();

        public IEnumerable<MealPlanItem> In(int day, MealType? meal = null) => Plan.Items.Where(i => i.Day == day && (meal == null || i.Meal == meal)).OrderBy(i => i.Id);
    }

    public class ShoppingLine
    {
        public string FoodName { get; set; }

        public string CategoryName { get; set; }

        public PreparationState PreparationState { get; set; }

        public decimal Grams { get; set; }
    }

    public class ShoppingList
    {
        public MealPlan Plan { get; set; }

        public IReadOnlyList<ShoppingLine> Lines { get; set; }
    }

    /// <summary>One day of a plan next to the same day of the food diary.</summary>
    public class PlanDiaryDay
    {
        public DateTime Date { get; set; }

        public IReadOnlyCollection<IFoodPortion> Planned { get; set; }

        /// <summary>Empty when nothing was recorded, which is unknown and not zero.</summary>
        public IReadOnlyCollection<IFoodPortion> Eaten { get; set; }

        /// <summary>Eaten minus planned; null unless every food on both sides has the value.</summary>
        public decimal? Difference(PlanNutrient nutrient)
        {
            var planned = nutrient.SumOf(Planned);
            var eaten = nutrient.SumOf(Eaten);
            return planned.IsComplete && eaten.IsComplete ? eaten.Amount - planned.Amount : null;
        }
    }

    public class PlanDiaryComparison
    {
        public MealPlan Plan { get; set; }

        public IReadOnlyList<PlanDiaryDay> Days { get; set; }

        /// <summary>In India time.</summary>
        public DateTime Today { get; set; }
    }

    /// <summary>The foods a person may choose from.</summary>
    public class FoodChoice
    {
        public IReadOnlyList<PlannerFood> Foods { get; set; }

        /// <summary>Public foods left out only because their origin and allergens are not confirmed.</summary>
        public int NotConfirmed { get; set; }

        public int PublicFoods { get; set; }
    }

    public class FoodDietRow
    {
        public int FoodId { get; set; }

        public string Name { get; set; }

        public string CategoryName { get; set; }

        public FoodStatus Status { get; set; }

        public FoodOrigin? Origin { get; set; }

        public Allergens? Allergens { get; set; }
    }
}
