using System.Collections.Generic;
using FitLife360.Core.Foods;

namespace FitLife360.Web.Models
{
    public class FoodLibraryViewModel
    {
        public FoodSearchResult Results { get; set; }

        public IReadOnlyList<PublicFoodCategory> Categories { get; set; } = new List<PublicFoodCategory>();
    }

    public class FoodCategoriesViewModel
    {
        public string LanguageCode { get; set; }

        public IReadOnlyList<PublicFoodCategory> Categories { get; set; } = new List<PublicFoodCategory>();
    }

    public class FoodCategoryViewModel
    {
        public string LanguageCode { get; set; }

        public PublicFoodCategory Category { get; set; }

        public FoodSearchResult Foods { get; set; }
    }

    public class FoodComparisonViewModel
    {
        public string FirstSlug { get; set; }

        public string SecondSlug { get; set; }

        public IReadOnlyList<FoodComparisonOption> Options { get; set; } = new List<FoodComparisonOption>();

        public FoodComparison Comparison { get; set; }

        public string Error { get; set; }
    }
}
