using System;
using System.Linq;
using System.Text.RegularExpressions;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Data.Seed;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Data
{
    [TestClass]
    public class LookupDataTests
    {
        private static readonly Regex UrlSafe = new Regex("^[a-z0-9]+(-[a-z0-9]+)*$");

        [TestMethod]
        public void Categories_AreTheApprovedEight_WithApprovedImageFolders()
        {
            var expected = new[]
            {
                Tuple.Create("Fruits", "fruits"),
                Tuple.Create("Vegetables", "vegetables"),
                Tuple.Create("Dry Fruits and Nuts", "nuts"),
                Tuple.Create("Cereals and Grains", "grains"),
                Tuple.Create("Dairy Products", "dairy"),
                Tuple.Create("Meat and Seafood", "meat-seafood"),
                Tuple.Create("Protein Foods", "protein-foods"),
                Tuple.Create("Beverages", "beverages")
            };

            var actual = LookupData.Categories.Select(c => Tuple.Create(c.Name, c.ImageFolder)).ToArray();

            CollectionAssert.AreEqual(expected, actual);
        }

        [TestMethod]
        public void Categories_HaveUniqueUrlSafeSlugsAndFolders()
        {
            var categories = LookupData.Categories;
            Assert.AreEqual(categories.Count, categories.Select(c => c.Slug).Distinct().Count());
            Assert.AreEqual(categories.Count, categories.Select(c => c.ImageFolder).Distinct().Count());
            foreach (var c in categories)
            {
                StringAssert.Matches(c.Slug, UrlSafe);
                StringAssert.Matches(c.ImageFolder, UrlSafe);
            }
        }

        [TestMethod]
        public void Languages_AreEnglishTeluguHindi_WithNativeNames()
        {
            CollectionAssert.AreEqual(new[] { "en", "te", "hi" }, LookupData.Languages.Select(l => l.Code).ToArray());
            Assert.AreEqual("తెలుగు", LookupData.Languages.Single(l => l.Code == "te").NativeName);
            Assert.AreEqual("हिन्दी", LookupData.Languages.Single(l => l.Code == "hi").NativeName);
        }

        [TestMethod]
        public void Nutrients_HaveUniqueCodes_AndOnlyAllowedUnits()
        {
            var nutrients = LookupData.Nutrients;
            Assert.AreEqual(nutrients.Count, nutrients.Select(n => n.Code).Distinct().Count());
            foreach (var n in nutrients)
            {
                CollectionAssert.Contains(LookupData.AllowedUnits.ToList(), n.Unit, n.Code);
            }
        }

        [TestMethod]
        public void Nutrients_CoverRequiredMacronutrients_AsCoreHeadlineFigures()
        {
            var core = LookupData.Nutrients.Where(n => n.IsCore).ToDictionary(n => n.Code, n => n.Unit);

            CollectionAssert.AreEquivalent(
                new[] { "ENERGY", "PROTEIN", "CARBOHYDRATE", "FAT_TOTAL", "FIBER_DIETARY", "SUGARS_TOTAL" },
                core.Keys.ToArray());
            Assert.AreEqual("kcal", core["ENERGY"]);
            Assert.IsTrue(core.Where(kv => kv.Key != "ENERGY").All(kv => kv.Value == "g"));
        }

        [TestMethod]
        public void Nutrients_IncludeVitaminsAndMinerals()
        {
            // The approved catalogue is exactly 27: 6 headline, 11 vitamins, 10 minerals.
            Assert.AreEqual(27, LookupData.Nutrients.Count);
            Assert.AreEqual(6, LookupData.Nutrients.Count(n => n.IsCore));
            Assert.AreEqual(11, LookupData.Nutrients.Count(n => n.Group == NutrientGroup.Vitamin));
            Assert.AreEqual(10, LookupData.Nutrients.Count(n => n.Group == NutrientGroup.Mineral));
        }

        [TestMethod]
        public void Sources_IfctIsPrimary_UsdaIsSecondary()
        {
            var sources = LookupData.Sources.ToDictionary(s => s.ShortName);
            Assert.AreEqual(1, sources["IFCT 2017"].Priority);
            Assert.AreEqual(2, sources["USDA FDC"].Priority);
            Assert.AreEqual(SourceType.FoodCompositionTable, sources["IFCT 2017"].SourceType);
            Assert.AreEqual(2017, sources["IFCT 2017"].PublicationYear);
        }

        [TestMethod]
        public void NutritionBasis_IsPer100Grams()
        {
            Assert.AreEqual(100, NutritionProfile.BasisGrams);
        }
    }
}
