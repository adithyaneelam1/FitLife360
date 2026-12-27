using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Tracking;

namespace FitLife360.Services.Diet
{
    /// <summary>What a saved plan shows, worked out without a database.</summary>
    public static class MealPlanRules
    {
        public const string NoLongerPublic = "This food is no longer in the food library with verified values.";

        /// <summary>By item id: foods that no longer fit the person's present choices, or are no longer public.</summary>
        public static IReadOnlyDictionary<int, string> Problems(IEnumerable<MealPlanItem> items, IReadOnlyDictionary<int, PlannerFood> publicFoods, DietPreferences preferences)
        {
            var problems = new Dictionary<int, string>();
            foreach (var item in items)
            {
                var problem = publicFoods.TryGetValue(item.FoodId, out var food) ? DietRules.WhyNot(food, preferences) : NoLongerPublic;
                if (problem != null)
                {
                    problems[item.Id] = problem;
                }
            }

            return problems;
        }

        /// <summary>One line per food and state, with the grams of all days together.</summary>
        public static IReadOnlyList<ShoppingLine> ShoppingLines(IEnumerable<MealPlanItem> items, IReadOnlyDictionary<int, string> categories)
        {
            return items.GroupBy(i => new { i.FoodId, i.PreparationState })
                .Select(g => new ShoppingLine
                {
                    FoodName = g.OrderByDescending(i => i.Id).First().FoodName,
                    PreparationState = g.Key.PreparationState,
                    CategoryName = categories.TryGetValue(g.Key.FoodId, out var category) ? category : "Other",
                    Grams = g.Sum(i => i.Grams)
                })
                .OrderBy(l => l.CategoryName, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.FoodName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static IReadOnlyList<PlanDiaryDay> Compare(MealPlan plan, IEnumerable<FoodLogEntry> diary)
        {
            var eaten = diary.ToLookup(e => e.LoggedOn.Date);
            return Enumerable.Range(0, plan.Days).Select(day => new PlanDiaryDay
            {
                Date = plan.StartsOn.AddDays(day),
                Planned = plan.Items.Where(i => i.Day == day).ToList(),
                Eaten = eaten[plan.StartsOn.AddDays(day)].ToList()
            }).ToList();
        }
    }
}
