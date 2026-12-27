using System;
using System.ComponentModel.DataAnnotations;

namespace FitLife360.Core.Enums
{
    public enum DietType
    {
        Vegetarian = 0,

        [Display(Name = "Vegetarian with eggs")]
        VegetarianWithEggs = 1,

        [Display(Name = "Non-vegetarian")]
        NonVegetarian = 2,

        Vegan = 3
    }

    /// <summary>Where a food comes from; confirmed by an Admin, never worked out from its category.</summary>
    public enum FoodOrigin
    {
        [Display(Name = "Plant")]
        Plant = 0,

        [Display(Name = "Dairy or honey")]
        DairyOrHoney = 1,

        [Display(Name = "Egg")]
        Egg = 2,

        [Display(Name = "Meat, fish or seafood")]
        MeatOrFish = 3
    }

    [Flags]
    public enum Allergens
    {
        None = 0,

        [Display(Name = "Gluten (wheat, barley, rye, oats)")]
        Gluten = 1,

        [Display(Name = "Shellfish")]
        Shellfish = 2,

        [Display(Name = "Egg")]
        Egg = 4,

        [Display(Name = "Fish")]
        Fish = 8,

        [Display(Name = "Peanut")]
        Peanut = 16,

        [Display(Name = "Tree nuts")]
        TreeNuts = 32,

        [Display(Name = "Milk")]
        Milk = 64,

        [Display(Name = "Soy")]
        Soy = 128,

        [Display(Name = "Sesame")]
        Sesame = 256,

        [Display(Name = "Mustard")]
        Mustard = 512
    }

    /// <summary>Who chose a food in a plan. The amounts are always calculated by code.</summary>
    public enum MealItemSource
    {
        Planner = 0,
        Own = 1,
        Ai = 2
    }
}
