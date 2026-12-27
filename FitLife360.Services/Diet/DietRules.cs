using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;

namespace FitLife360.Services.Diet
{
    /// <summary>Which foods fit a person's diet, allergies and choices. Unknown never counts as "fits".</summary>
    public static class DietRules
    {
        public const string NotConfirmed = "Its origin and allergens are not confirmed yet.";

        /// <summary>The order on every page: the evening snack comes before dinner.</summary>
        public static readonly IReadOnlyList<MealType> Meals = new[] { MealType.Breakfast, MealType.Lunch, MealType.Snack, MealType.Dinner };

        public static readonly IReadOnlyList<Allergens> AllAllergens = Enum.GetValues(typeof(Allergens)).Cast<Allergens>().Where(a => a != Allergens.None).ToList();

        public static string NameOf(MealType meal) => meal == MealType.Snack ? "Evening snack" : meal.ToString();

        public static IEnumerable<Allergens> Split(Allergens allergens) => AllAllergens.Where(a => (allergens & a) != 0);

        /// <summary>Unknown numbers from a changed form are dropped.</summary>
        public static Allergens Join(IEnumerable<Allergens> allergens) => (allergens ?? new Allergens[0]).Where(AllAllergens.Contains).Aggregate(Allergens.None, (all, a) => all | a);

        /// <summary>For example "Vegetarian · Avoids peanut, milk".</summary>
        public static string Describe(DietPreferences preferences)
        {
            var avoids = Split(preferences.Allergens).Select(NameInSentence).ToList();
            return EnumText.Of(preferences.Diet) + (avoids.Count == 0 ? string.Empty : " · Avoids " + string.Join(", ", avoids));
        }

        /// <summary>Null when the person may have this food, otherwise why not.</summary>
        public static string WhyNot(PlannerFood food, DietPreferences preferences)
        {
            if (preferences.LeftOutFoods.Any(f => f.FoodId == food.Id))
            {
                return "You left this food out.";
            }

            var needsOrigin = preferences.Diet != DietType.NonVegetarian;
            if (needsOrigin && food.Origin == null || preferences.Allergens != Allergens.None && food.Allergens == null)
            {
                return NotConfirmed;
            }

            if (needsOrigin && !Fits(food.Origin.Value, preferences.Diet))
            {
                return "It does not fit your diet (" + EnumText.Of(preferences.Diet).ToLowerInvariant() + ").";
            }

            var contained = Split(preferences.Allergens & (food.Allergens ?? Allergens.None)).Select(NameInSentence).ToList();
            return contained.Count == 0 ? null : "It contains " + string.Join(", ", contained) + ".";
        }

        /// <summary>Errors in what an Admin confirms about a food, so an obvious slip never reaches a person with an allergy.</summary>
        public static IEnumerable<string> Contradictions(FoodOrigin origin, Allergens allergens)
        {
            if (origin == FoodOrigin.Egg && (allergens & Allergens.Egg) == 0)
            {
                yield return "A food made from egg contains the allergen egg.";
            }

            if (origin == FoodOrigin.Plant && (allergens & (Allergens.Milk | Allergens.Egg | Allergens.Fish | Allergens.Shellfish)) != 0)
            {
                yield return "A food with milk, egg, fish or shellfish is not a plant food.";
            }

            if (origin != FoodOrigin.MeatOrFish && (allergens & (Allergens.Fish | Allergens.Shellfish)) != 0)
            {
                yield return "A food with fish or shellfish has the origin meat, fish or seafood.";
            }

            if (origin == FoodOrigin.DairyOrHoney && (allergens & Allergens.Egg) != 0)
            {
                yield return "A food with egg has the origin egg, or meat, fish or seafood.";
            }
        }

        private static bool Fits(FoodOrigin origin, DietType diet)
        {
            switch (diet)
            {
                case DietType.Vegan:
                    return origin == FoodOrigin.Plant;
                case DietType.Vegetarian:
                    return origin == FoodOrigin.Plant || origin == FoodOrigin.DairyOrHoney;
                case DietType.VegetarianWithEggs:
                    return origin != FoodOrigin.MeatOrFish;
                default:
                    return true;
            }
        }

        private static string NameInSentence(Allergens allergen) => allergen == Allergens.Gluten ? "gluten" : EnumText.Of(allergen).ToLowerInvariant();
    }
}
