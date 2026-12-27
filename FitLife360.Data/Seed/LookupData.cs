using System.Collections.Generic;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;

namespace FitLife360.Data.Seed
{
    /// <summary>
    /// Approved reference (lookup) data for the Food &amp; Nutrition Encyclopedia.
    ///
    /// IMPORTANT: this file defines categories, languages, nutrient DEFINITIONS (name + unit) and
    /// citable sources only. It deliberately contains NO nutrient amounts for any food — all values
    /// are entered by editors from a cited source and verified by a different Admin.
    /// </summary>
    public static class LookupData
    {
        public static IReadOnlyList<FoodCategory> Categories => new[]
        {
            Category("Fruits", "fruits", "fruits", 1),
            Category("Vegetables", "vegetables", "vegetables", 2),
            Category("Dry Fruits and Nuts", "dry-fruits-and-nuts", "nuts", 3),
            Category("Cereals and Grains", "cereals-and-grains", "grains", 4),
            Category("Dairy Products", "dairy-products", "dairy", 5),
            Category("Meat and Seafood", "meat-and-seafood", "meat-seafood", 6),
            Category("Protein Foods", "protein-foods", "protein-foods", 7),
            Category("Beverages", "beverages", "beverages", 8)
        };

        public static IReadOnlyList<Language> Languages => new[]
        {
            new Language { Code = Language.EnglishCode, Name = "English", NativeName = "English", SortOrder = 1 },
            new Language { Code = Language.TeluguCode, Name = "Telugu", NativeName = "తెలుగు", SortOrder = 2 },
            new Language { Code = Language.HindiCode, Name = "Hindi", NativeName = "हिन्दी", SortOrder = 3 }
        };

        public static IReadOnlyList<Nutrient> Nutrients => new[]
        {
            // Energy & macronutrients (headline figures)
            Nutrient("ENERGY", "Energy", "kcal", NutrientGroup.EnergyAndMacronutrients, 10, true),
            Nutrient("PROTEIN", "Protein", "g", NutrientGroup.EnergyAndMacronutrients, 20, true),
            Nutrient("CARBOHYDRATE", "Carbohydrate", "g", NutrientGroup.EnergyAndMacronutrients, 30, true),
            Nutrient("FAT_TOTAL", "Total fat", "g", NutrientGroup.EnergyAndMacronutrients, 40, true),
            Nutrient("FIBER_DIETARY", "Dietary fiber", "g", NutrientGroup.EnergyAndMacronutrients, 50, true),
            Nutrient("SUGARS_TOTAL", "Total sugars", "g", NutrientGroup.EnergyAndMacronutrients, 60, true),

            // Vitamins
            Nutrient("VIT_A_RAE", "Vitamin A (RAE)", "µg", NutrientGroup.Vitamin, 110),
            Nutrient("THIAMINE", "Thiamine (B1)", "mg", NutrientGroup.Vitamin, 120),
            Nutrient("RIBOFLAVIN", "Riboflavin (B2)", "mg", NutrientGroup.Vitamin, 130),
            Nutrient("NIACIN", "Niacin (B3)", "mg", NutrientGroup.Vitamin, 140),
            Nutrient("VIT_B6", "Vitamin B6", "mg", NutrientGroup.Vitamin, 150),
            Nutrient("FOLATE", "Folate (B9)", "µg", NutrientGroup.Vitamin, 160),
            Nutrient("VIT_B12", "Vitamin B12", "µg", NutrientGroup.Vitamin, 170),
            Nutrient("VIT_C", "Vitamin C", "mg", NutrientGroup.Vitamin, 180),
            Nutrient("VIT_D", "Vitamin D", "µg", NutrientGroup.Vitamin, 190),
            Nutrient("VIT_E", "Vitamin E", "mg", NutrientGroup.Vitamin, 200),
            Nutrient("VIT_K", "Vitamin K", "µg", NutrientGroup.Vitamin, 210),

            // Minerals
            Nutrient("CALCIUM", "Calcium", "mg", NutrientGroup.Mineral, 310),
            Nutrient("IRON", "Iron", "mg", NutrientGroup.Mineral, 320),
            Nutrient("MAGNESIUM", "Magnesium", "mg", NutrientGroup.Mineral, 330),
            Nutrient("PHOSPHORUS", "Phosphorus", "mg", NutrientGroup.Mineral, 340),
            Nutrient("POTASSIUM", "Potassium", "mg", NutrientGroup.Mineral, 350),
            Nutrient("SODIUM", "Sodium", "mg", NutrientGroup.Mineral, 360),
            Nutrient("ZINC", "Zinc", "mg", NutrientGroup.Mineral, 370),
            Nutrient("COPPER", "Copper", "mg", NutrientGroup.Mineral, 380),
            Nutrient("MANGANESE", "Manganese", "mg", NutrientGroup.Mineral, 390),
            Nutrient("SELENIUM", "Selenium", "µg", NutrientGroup.Mineral, 400)
        };

        /// <summary>Approved sources: IFCT 2017 (primary) and USDA FoodData Central (secondary).</summary>
        public static IReadOnlyList<Source> Sources => new[]
        {
            new Source
            {
                ShortName = "IFCT 2017",
                Title = "Indian Food Composition Tables 2017",
                Authors = "Longvah T, Ananthan R, Bhaskarachary K, Venkaiah K",
                Organization = "National Institute of Nutrition (Indian Council of Medical Research), Hyderabad",
                SourceType = SourceType.FoodCompositionTable,
                PublicationYear = 2017,
                Url = "https://www.nin.res.in/",
                Priority = 1,
                Notes = "Primary source. Record the IFCT food code in each nutrition profile's source reference."
            },
            new Source
            {
                ShortName = "USDA FDC",
                Title = "FoodData Central",
                Organization = "U.S. Department of Agriculture, Agricultural Research Service",
                SourceType = SourceType.GovernmentDatabase,
                Url = "https://fdc.nal.usda.gov/",
                Priority = 2,
                Notes = "Secondary source. Record the FDC ID in each nutrition profile's source reference."
            }
        };

        public static readonly IReadOnlyList<string> AllowedUnits = new[] { "kcal", "g", "mg", "µg" };

        private static FoodCategory Category(string name, string slug, string folder, int order)
        {
            return new FoodCategory { Name = name, Slug = slug, ImageFolder = folder, SortOrder = order };
        }

        private static Nutrient Nutrient(string code, string name, string unit, NutrientGroup group, int order, bool isCore = false)
        {
            return new Nutrient { Code = code, Name = name, Unit = unit, Group = group, SortOrder = order, IsCore = isCore };
        }
    }
}
