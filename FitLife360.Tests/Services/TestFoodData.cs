using System.IO;
using System.Linq;
using System.Text;
using FitLife360.Services.Imports;
using Newtonsoft.Json.Linq;

namespace FitLife360.Tests.Services
{
    /// <summary>Import data with invented values, made from tools/food-sample-review/food-data.example.json.</summary>
    internal static class TestFoodData
    {
        public static string ExampleJson()
        {
            using (var stream = typeof(TestFoodData).Assembly.GetManifestResourceStream("FitLife360.Tests.food-data.example.json"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        /// <summary>Ten copies of the example food (the number the import requires), "Example Food 1" to "Example Food 10".</summary>
        public static FoodImportDataset TenFoods()
        {
            var data = JObject.Parse(ExampleJson());
            var example = data["foods"].Single();
            data["foods"] = new JArray(Enumerable.Range(1, 10).Select(number =>
            {
                var food = example.DeepClone();
                food["slug"] = food["slug"] + "-" + number;
                foreach (var text in new[] { food["name"], food["scientificName"] }.Concat(food["names"].SelectMany(n => new[] { n["name"], n["transliteration"] })).ToList())
                {
                    text.Replace(text + " " + number);
                }

                return food;
            }));
            return FoodImportDataset.Parse(data.ToString());
        }
    }
}
