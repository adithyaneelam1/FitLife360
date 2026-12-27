using System.Collections.Generic;
using System.IO;
using System.Linq;
using FitLife360.Services.Foods;
using FitLife360.Services.Imports;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class FoodImportPreparationTests
    {
        [TestMethod]
        public void Example_IsAValidFile_WithInventedValues()
        {
            var example = FoodImportDataset.Parse(TestFoodData.ExampleJson());
            var food = example.Foods.Single();
            Assert.AreEqual(SlugGenerator.Generate(food.EnglishName), food.Key);
            CollectionAssert.AreEquivalent(new[] { "te", "hi" }, food.Names.Select(n => n.LanguageCode).ToArray());
            Assert.AreEqual("Example Source", example.Sources.Single().ShortName);
            Assert.AreEqual("Example Source", food.Nutrition.SourceShortName);
            Assert.IsTrue(food.HealthNotes.Any() && food.References.Any());

            var ten = TestFoodData.TenFoods().Foods;
            Assert.AreEqual(10, ten.Select(f => f.Key).Distinct().Count());
            Assert.IsTrue(ten.All(f => f.Key == SlugGenerator.Generate(f.EnglishName)));
        }

        [TestMethod]
        public void Adapter_ResolvesServiceInputs_ConvertsEnergy_AndOmitsMissingValues()
        {
            var lookups = new FoodImportLookupReport();
            lookups.Categories["fruits"] = 5;
            lookups.Languages["te"] = 2; lookups.Languages["hi"] = 3;
            lookups.Sources["Example Source"] = 1;
            lookups.Nutrients["ENERGY"] = 1; lookups.Nutrients["PROTEIN"] = 2; lookups.Nutrients["FAT_TOTAL"] = 4; lookups.Nutrients["CARBOHYDRATE"] = 3; lookups.Nutrients["FIBER_DIETARY"] = 5;
            var draft = TestFoodData.TenFoods().Foods[0];
            draft.Nutrition.ValuesByNutrientCode.Remove("ENERGY"); // only the kJ value is left
            var prepared = FoodImportAdapter.Prepare(draft, lookups);
            Assert.IsNotNull(prepared);
            Assert.AreEqual(5, prepared.Food.CategoryId);
            Assert.AreEqual(2, prepared.Names.Count);
            Assert.AreEqual(119.503m, prepared.Nutrition.Values[1]); // 500 kJ / 4.184, rounded to 3 places
            Assert.AreEqual(10m, prepared.Nutrition.Values[2]);
            Assert.IsFalse(prepared.Nutrition.Values.ContainsKey(5)); // the example has no fiber value
            Assert.AreEqual(1, prepared.Nutrition.SourceId);
        }

        [TestMethod]
        public void Dataset_LoadsTenCorrectedFoods()
        {
            var dataset = FoodImportDataset.LoadEmbedded();
            if (dataset == null)
            {
                Assert.Inconclusive("This build has no food data file (docs/food-data.md).");
            }

            Assert.AreEqual(10, dataset.Foods.Count);
            Assert.AreEqual(4, dataset.Sources.Count);
            foreach (var food in dataset.Foods)
            {
                Assert.AreEqual(SlugGenerator.Generate(food.EnglishName), food.Key, "The dataset slug must be the one the food will get.");
                CollectionAssert.AreEquivalent(new[] { "te", "hi" }, food.Names.Select(n => n.LanguageCode).ToArray(), food.Key);
                Assert.IsTrue(food.HealthNotes.All(n => n.LanguageCode == "en"), food.Key);
                Assert.IsFalse(food.HealthNotes.Any(n => n.Title == "Allergy review" || n.Body.Contains("Prepare pulses safely")), food.Key);
                Assert.IsTrue(food.Nutrition.ValuesByNutrientCode.ContainsKey("ENERGY"), food.Key);
            }
        }

        [TestMethod]
        public void Dataset_RejectsMalformedFilesAndUndeclaredSources()
        {
            Assert.ThrowsException<InvalidDataException>(() => FoodImportDataset.Parse("{ not json"));
            Assert.ThrowsException<InvalidDataException>(() => FoodImportDataset.Parse("{}"));
            const string unknownSource = "{\"defaults\":{\"nutritionBasisGrams\":100},\"sources\":[],\"foods\":[{\"name\":\"X\",\"nutritionProfiles\":[{\"sourceKey\":\"NOPE\"}]}]}";
            var error = Assert.ThrowsException<InvalidDataException>(() => FoodImportDataset.Parse(unknownSource));
            StringAssert.Contains(error.Message, "NOPE");
        }

        [TestMethod]
        public void MissingNutrientAndBelowDetectionDoNotBecomeZero()
        {
            var draft = TestFoodData.TenFoods().Foods[0];
            Assert.IsFalse(draft.Nutrition.ValuesByNutrientCode["FIBER_DIETARY"].HasValue);
            Assert.IsFalse(draft.Nutrition.ValuesByNutrientCode.ContainsKey("VIT_C"));
        }
    }
}
