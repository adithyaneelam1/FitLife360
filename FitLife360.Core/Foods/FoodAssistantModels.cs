using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    /// <summary>One public food with the values of its verified primary profile. A value that is missing is not in the list.</summary>
    public class FoodNutrition
    {
        public string Name { get; set; }

        public string Slug { get; set; }

        public string CategoryName { get; set; }

        public string CategorySlug { get; set; }

        public PreparationState PreparationState { get; set; }

        public IEnumerable<string> OtherNames { get; set; } = new string[0];

        /// <summary>Other names in English letters.</summary>
        public IEnumerable<string> Transliterations { get; set; } = new string[0];

        public IEnumerable<NutrientAmount> Amounts { get; set; } = new NutrientAmount[0];

        /// <summary>Null when the value is not available.</summary>
        public decimal? AmountOf(string code) => Amounts.FirstOrDefault(a => a.Code == code)?.Amount;
    }

    /// <summary>
    /// What the Food Assistant shows from the Food encyclopedia, put together by code and never by the
    /// model. One of Food, Comparison and List is set.
    /// </summary>
    public class FoodAnswer
    {
        public FoodDetails Food { get; set; }

        public FoodComparison Comparison { get; set; }

        public FoodList List { get; set; }

        /// <summary>Nutrients the question names, shown with the main values.</summary>
        public IReadOnlyCollection<string> AskedCodes { get; set; } = new string[0];

        /// <summary>The foods a next question means with "it" or "them".</summary>
        public IReadOnlyList<string> Slugs { get; set; } = new string[0];
    }

    /// <summary>A search result or a list of alternatives.</summary>
    public class FoodList
    {
        public string Title { get; set; }

        /// <summary>How the foods were chosen and sorted, and what was left out.</summary>
        public string Criteria { get; set; }

        /// <summary>The food the others are alternatives to; null for a search.</summary>
        public FoodNutrition AlternativeTo { get; set; }

        public IReadOnlyList<FoodListColumn> Columns { get; set; } = new FoodListColumn[0];

        public IReadOnlyList<FoodNutrition> Foods { get; set; } = new FoodNutrition[0];
    }

    public class FoodListColumn
    {
        public string Code { get; set; }

        public string Name { get; set; }
    }
}
