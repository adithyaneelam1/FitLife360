using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// The publishing checklist. A food can be published only when every check passes.
    /// Public pages additionally require a VERIFIED primary nutrition profile at read time,
    /// so a published food disappears automatically if its nutrition later loses verification.
    /// </summary>
    public static class FoodPublishingRules
    {
        public const string CategoryKey = "category";
        public const string NamesKey = "names";
        public const string DescriptionKey = "description";
        public const string ImageKey = "image";
        public const string NutritionKey = "nutrition";
        public const string ReferencesKey = "references";
        public const string CitationsKey = "citations";
        public const string NotArchivedKey = "not-archived";

        public static IReadOnlyList<PublishCheck> Evaluate(FoodPublishingSnapshot food)
        {
            return new List<PublishCheck>
            {
                new PublishCheck(NotArchivedKey, "Food is not archived", food.Status != FoodStatus.Archived),
                new PublishCheck(CategoryKey, "Category selected and active", food.CategoryActive),
                new PublishCheck(NamesKey, "English, Telugu and Hindi names", food.HasEnglishName && food.HasTeluguName && food.HasHindiName),
                new PublishCheck(DescriptionKey, "Description", food.HasDescription),
                new PublishCheck(ImageKey, "Primary image with alt text, credit and licence", food.HasCreditedPrimaryImage),
                new PublishCheck(NutritionKey, "Verified primary nutrition profile", food.HasVerifiedPrimaryProfile),
                new PublishCheck(ReferencesKey, "At least one reference", food.ReferenceCount > 0),
                new PublishCheck(CitationsKey, "Every benefit, precaution and protein note cites a source", food.UncitedHealthNotes == 0)
            };
        }

        public static bool CanPublish(IEnumerable<PublishCheck> checks)
        {
            return checks.All(c => c.Passed);
        }
    }
}
