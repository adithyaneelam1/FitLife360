using System.Linq;

namespace FitLife360.Data.Seed
{
    /// <summary>
    /// Inserts missing lookup rows, matched on their natural key. Existing rows are never
    /// overwritten, so admin edits (descriptions, sort order, deactivation) survive every deployment.
    /// </summary>
    public static class LookupDataSeeder
    {
        public static void Seed(FitLife360DbContext context)
        {
            foreach (var language in LookupData.Languages)
            {
                if (!context.Languages.Any(l => l.Code == language.Code))
                {
                    context.Languages.Add(language);
                }
            }

            foreach (var category in LookupData.Categories)
            {
                if (!context.FoodCategories.Any(c => c.Slug == category.Slug))
                {
                    context.FoodCategories.Add(category);
                }
            }

            foreach (var nutrient in LookupData.Nutrients)
            {
                if (!context.Nutrients.Any(n => n.Code == nutrient.Code))
                {
                    context.Nutrients.Add(nutrient);
                }
            }

            foreach (var source in LookupData.Sources)
            {
                if (!context.Sources.Any(s => s.ShortName == source.ShortName))
                {
                    context.Sources.Add(source);
                }
            }

            context.SaveChanges();
        }
    }
}
