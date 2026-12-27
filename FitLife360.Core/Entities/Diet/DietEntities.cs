using System;
using System.Collections.Generic;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Diet
{
    /// <summary>
    /// Origin and allergens of a food, confirmed by an Admin. A food without this row is "not
    /// confirmed": it is never offered to someone with a diet or an allergy.
    /// </summary>
    public class FoodDietInfo : BaseEntity
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public FoodOrigin Origin { get; set; }

        public Allergens Allergens { get; set; }

        /// <summary>What the confirmation is based on.</summary>
        public string Basis { get; set; }

        /// <summary>AspNetUsers.Id (no FK, like the other audit fields).</summary>
        public string ConfirmedByUserId { get; set; }

        public DateTime ConfirmedAtUtc { get; set; }

        public byte[] RowVersion { get; set; }
    }

    // Private from here on: only the person in UserId may read or change these; Admins get no exception.

    /// <summary>Diet, allergies and foods to leave out; one row per person.</summary>
    public class DietPreferences : PrivateRecord
    {
        public DietType Diet { get; set; }

        public Allergens Allergens { get; set; }

        public virtual ICollection<DietLeftOutFood> LeftOutFoods { get; set; } = new List<DietLeftOutFood>();
    }

    public class DietLeftOutFood
    {
        public int DietPreferencesId { get; set; }

        public virtual DietPreferences DietPreferences { get; set; }

        public int FoodId { get; set; }

        public virtual Food Food { get; set; }
    }

    /// <summary>One day or one week of meals. The goals are kept as they were when the plan was made.</summary>
    public class MealPlan : PrivateRecord
    {
        public string Name { get; set; }

        /// <summary>In India time; no time part.</summary>
        public DateTime StartsOn { get; set; }

        public int Days { get; set; }

        public int DailyCalories { get; set; }

        public int? DailyProteinGrams { get; set; }

        public int? DailyCarbohydrateGrams { get; set; }

        public int? DailyFatGrams { get; set; }

        public virtual ICollection<MealPlanItem> Items { get; set; } = new List<MealPlanItem>();
    }

    /// <summary>
    /// A food in a plan. Like the food diary it copies the verified values per 100 g. Null = not
    /// available in the source, never zero.
    /// </summary>
    public class MealPlanItem : BaseEntity, IFoodPortion
    {
        public int MealPlanId { get; set; }

        public virtual MealPlan MealPlan { get; set; }

        /// <summary>0 for the first day of the plan.</summary>
        public int Day { get; set; }

        public MealType Meal { get; set; }

        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public string FoodName { get; set; }

        public PreparationState PreparationState { get; set; }

        public decimal Grams { get; set; }

        public decimal? CaloriesPer100g { get; set; }

        public decimal? ProteinPer100g { get; set; }

        public decimal? CarbohydratePer100g { get; set; }

        public decimal? FatPer100g { get; set; }

        public MealItemSource Source { get; set; }

        public decimal? Calories => CaloriesPer100g * Grams / 100m;

        public decimal? Protein => ProteinPer100g * Grams / 100m;

        public decimal? Carbohydrate => CarbohydratePer100g * Grams / 100m;

        public decimal? Fat => FatPer100g * Grams / 100m;
    }
}
