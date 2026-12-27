using System;
using FitLife360.Core.Foods;
using FitLife360.Services.Common;

namespace FitLife360.Services.Foods
{
    /// <summary>Normalises public search input and compares nutrient amounts.</summary>
    public static class FoodSearchRules
    {
        public const int MaxQueryLength = 100;
        public const int DefaultPageSize = 24;
        public const int MaxPageSize = 48;

        /// <summary>Keeps the row offset (page x size) inside int range for hand-typed page numbers.</summary>
        public const int MaxPage = 100000;

        public static FoodSearchCriteria Normalize(FoodSearchCriteria input)
        {
            input = input ?? new FoodSearchCriteria();
            var result = new FoodSearchCriteria
            {
                Query = TextNormalizer.Truncate(TextNormalizer.Clean(input.Query), MaxQueryLength),
                CategorySlug = TextNormalizer.Clean(input.CategorySlug)?.ToLowerInvariant(),
                Sort = Enum.IsDefined(typeof(FoodSearchSort), input.Sort) ? input.Sort : FoodSearchSort.NameAscending,
                Page = input.Page < 1 ? 1 : Math.Min(input.Page, MaxPage),
                PageSize = input.PageSize < 1 ? DefaultPageSize : Math.Min(input.PageSize, MaxPageSize)
            };

            NormalizeRange(input.MinCalories, input.MaxCalories, out var minCal, out var maxCal);
            NormalizeRange(input.MinProtein, input.MaxProtein, out var minPro, out var maxPro);
            result.MinCalories = minCal;
            result.MaxCalories = maxCal;
            result.MinProtein = minPro;
            result.MaxProtein = maxPro;
            return result;
        }

        /// <summary>Negative bounds are ignored; reversed bounds are swapped.</summary>
        public static void NormalizeRange(decimal? min, decimal? max, out decimal? normalizedMin, out decimal? normalizedMax)
        {
            normalizedMin = min.HasValue && min.Value >= 0 ? min : null;
            normalizedMax = max.HasValue && max.Value >= 0 ? max : null;
            if (normalizedMin.HasValue && normalizedMax.HasValue && normalizedMin.Value > normalizedMax.Value)
            {
                var swap = normalizedMin;
                normalizedMin = normalizedMax;
                normalizedMax = swap;
            }
        }

        /// <summary>Which food has more; no winner when either value is missing.</summary>
        public static ComparisonWinner Higher(decimal? first, decimal? second)
        {
            if (!first.HasValue || !second.HasValue)
            {
                return ComparisonWinner.None;
            }

            if (first.Value == second.Value)
            {
                return ComparisonWinner.Equal;
            }

            return first.Value > second.Value ? ComparisonWinner.First : ComparisonWinner.Second;
        }
    }
}
