using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Services.Ai;
using FitLife360.Services.Diet;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>The Diet Planner without a database. All foods and values are made up.</summary>
    [TestClass]
    public class DietPlannerTests
    {
        private static readonly DateTime Monday = new DateTime(2027, 1, 4);

        private static int _nextId;

        private static PlannerFood Food(string category, decimal? calories, decimal? protein, decimal? carbs, decimal? fat, FoodOrigin? origin = FoodOrigin.Plant, Allergens? allergens = Allergens.None, PreparationState state = PreparationState.Raw)
        {
            var id = Interlocked.Increment(ref _nextId);
            return new PlannerFood { Id = id, Name = "Food " + id, CategoryName = category, CategorySlug = category, PreparationState = state, CaloriesPer100g = calories, ProteinPer100g = protein, CarbohydratePer100g = carbs, FatPer100g = fat, Origin = origin, Allergens = allergens };
        }

        /// <summary>Four or more foods of every category.</summary>
        private static List<PlannerFood> Library()
        {
            var foods = new List<PlannerFood>();
            for (var i = 0; i < 4; i++)
            {
                foods.Add(Food("cereals-and-grains", 340 + i * 5, 8 + i, 70, 2));
                foods.Add(Food("protein-foods", 330 + i * 5, 20 + i, 55, 3));
                foods.Add(Food("vegetables", 25 + i * 5, 2, 5, 0.3m));
                foods.Add(Food("fruits", 50 + i * 10, 1, 13, 0.3m));
                foods.Add(Food("dairy-products", 60 + i * 5, 3.5m, 5, 3, FoodOrigin.DairyOrHoney, Allergens.Milk));
                foods.Add(Food("dry-fruits-and-nuts", 580, 20, 20, 50, FoodOrigin.Plant, Allergens.TreeNuts));
                foods.Add(Food("meat-and-seafood", 120 + i * 10, 22, 0, 4, FoodOrigin.MeatOrFish));
            }

            return foods;
        }

        private static DietPreferences Prefers(DietType diet, Allergens allergens = Allergens.None, params int[] leftOut)
        {
            return new DietPreferences { Diet = diet, Allergens = allergens, LeftOutFoods = leftOut.Select(id => new DietLeftOutFood { FoodId = id }).ToList() };
        }

        private static MealPlanItem Item(PlannerFood food, decimal grams, int day = 0, MealType meal = MealType.Lunch, int id = 0)
        {
            return new MealPlanItem { Id = id, FoodId = food.Id, FoodName = food.Name, PreparationState = food.PreparationState, Grams = grams, Day = day, Meal = meal, CaloriesPer100g = food.CaloriesPer100g, ProteinPer100g = food.ProteinPer100g, CarbohydratePer100g = food.CarbohydratePer100g, FatPer100g = food.FatPer100g };
        }

        private static FoodLogEntry Eaten(DateTime date, decimal grams, decimal? calories, decimal? fat = 1) => new FoodLogEntry { LoggedOn = date, Grams = grams, CaloriesPer100g = calories, ProteinPer100g = 10, CarbohydratePer100g = 20, FatPer100g = fat };

        // ----- Nutrition -----

        [TestMethod]
        public void Totals_AreExact_AndNeverTurnAMissingValueIntoZero()
        {
            var full = Item(Food("fruits", 89.5m, 1.1m, 22.8m, 0.3m), 150);
            var noFat = Item(Food("fruits", 60, 0.8m, 15, null), 80);
            Assert.AreEqual(134.25m, full.Calories);
            Assert.AreEqual(1.65m, full.Protein);
            Assert.IsNull(noFat.Fat);

            var both = new[] { full, noFat };
            Assert.AreEqual(182.25m, PlanNutrient.Calories.SumOf(both).Amount);
            Assert.IsTrue(PlanNutrient.Calories.SumOf(both).IsComplete);
            var fat = PlanNutrient.Fat.SumOf(both);
            Assert.AreEqual(0.45m, fat.Amount);
            Assert.AreEqual(1, fat.Missing);
            Assert.IsFalse(fat.IsComplete);
            Assert.IsNull(PlanNutrient.Fat.SumOf(new[] { noFat }).Amount);
            Assert.IsNull(PlanNutrient.Fat.SumOf(new MealPlanItem[0]).Amount);
        }

        [TestMethod]
        public void Compare_ShowsADifferenceOnlyWhenBothSidesAreComplete()
        {
            var plan = new MealPlan { StartsOn = Monday, Days = 7, Items = { Item(Food("fruits", 100, 10, 20, 1), 200), Item(Food("fruits", 100, 10, 20, null), 100, 1) } };
            var days = MealPlanRules.Compare(plan, new[] { Eaten(Monday, 250, 100), Eaten(Monday.AddDays(1), 100, 100), Eaten(Monday.AddDays(9), 100, 100) });

            Assert.AreEqual(7, days.Count);
            Assert.AreEqual(50m, days[0].Difference(PlanNutrient.Calories));
            Assert.AreEqual(0m, days[1].Difference(PlanNutrient.Calories));
            Assert.IsNull(days[1].Difference(PlanNutrient.Fat), "the planned food has no fat value");
            Assert.AreEqual(0, days[2].Eaten.Count);
            Assert.IsNull(days[2].Difference(PlanNutrient.Calories), "nothing recorded is not zero");
        }

        // ----- Which foods -----

        [TestMethod]
        public void WhyNot_FollowsDietAllergiesAndChoices()
        {
            var plant = Food("vegetables", 20, 1, 3, 0);
            var milk = Food("dairy-products", 60, 3, 5, 3, FoodOrigin.DairyOrHoney, Allergens.Milk);
            var egg = Food("protein-foods", 150, 12, 1, 10, FoodOrigin.Egg, Allergens.Egg);
            var fish = Food("meat-and-seafood", 120, 20, 0, 4, FoodOrigin.MeatOrFish, Allergens.Fish);
            var all = new[] { plant, milk, egg, fish };
            Func<DietPreferences, int> allowed = p => all.Count(f => DietRules.WhyNot(f, p) == null);

            Assert.AreEqual(1, allowed(Prefers(DietType.Vegan)));
            Assert.AreEqual(2, allowed(Prefers(DietType.Vegetarian)));
            Assert.AreEqual(3, allowed(Prefers(DietType.VegetarianWithEggs)));
            Assert.AreEqual(4, allowed(Prefers(DietType.NonVegetarian)));
            Assert.AreEqual(2, allowed(Prefers(DietType.NonVegetarian, Allergens.Milk | Allergens.Fish)));
            Assert.AreEqual("It contains milk.", DietRules.WhyNot(milk, Prefers(DietType.Vegetarian, Allergens.Milk | Allergens.Soy)));
            StringAssert.Contains(DietRules.WhyNot(plant, Prefers(DietType.NonVegetarian, Allergens.None, plant.Id)), "left this food out");
        }

        [TestMethod]
        public void WhyNot_TreatsAnUnconfirmedFoodAsUnsafe_NeverGuessingFromItsCategory()
        {
            // Protein Foods holds eggs and pulses alike, so even a "vegetable" is not assumed to be vegetarian.
            foreach (var category in new[] { "vegetables", "fruits", "protein-foods" })
            {
                var food = Food(category, 50, 2, 5, 1, null, null);
                Assert.AreEqual(DietRules.NotConfirmed, DietRules.WhyNot(food, Prefers(DietType.Vegetarian)));
                Assert.AreEqual(DietRules.NotConfirmed, DietRules.WhyNot(food, Prefers(DietType.NonVegetarian, Allergens.Peanut)));
                Assert.IsNull(DietRules.WhyNot(food, Prefers(DietType.NonVegetarian)));
            }
        }

        [TestMethod]
        public void Contradictions_StopObviousSlips()
        {
            Assert.IsTrue(DietRules.Contradictions(FoodOrigin.Egg, Allergens.None).Any());
            Assert.IsTrue(DietRules.Contradictions(FoodOrigin.Plant, Allergens.Milk).Any());
            Assert.IsTrue(DietRules.Contradictions(FoodOrigin.Egg, Allergens.Egg | Allergens.Fish).Any());
            Assert.IsTrue(DietRules.Contradictions(FoodOrigin.DairyOrHoney, Allergens.Egg).Any());
            Assert.IsFalse(DietRules.Contradictions(FoodOrigin.Plant, Allergens.Peanut | Allergens.Gluten).Any());
            Assert.IsFalse(DietRules.Contradictions(FoodOrigin.MeatOrFish, Allergens.Fish).Any());
            Assert.IsFalse(DietRules.Contradictions(FoodOrigin.DairyOrHoney, Allergens.None).Any(), "honey has no milk");
            Assert.AreEqual(Allergens.Milk | Allergens.Soy, DietRules.Join(new[] { Allergens.Milk, Allergens.Soy, (Allergens)4096, Allergens.None }));
        }

        [TestMethod]
        public void PlannerFoods_AreOnlyPublicFoods_WithTheirVerifiedValues()
        {
            var category = new FoodCategory { Name = "Fruits", Slug = "fruits", IsActive = true };
            var hidden = new FoodCategory { Name = "Old", Slug = "old", IsActive = false };
            Func<int, FoodStatus, VerificationStatus, FoodCategory, Food> make = (id, status, verification, c) =>
            {
                var food = new Food { Id = id, Name = "F" + id, Status = status, FoodCategory = c };
                food.NutritionProfiles.Add(Profile(verification, true, 90));
                food.NutritionProfiles.Add(Profile(VerificationStatus.Verified, false, 999)); // not the primary one
                return food;
            };
            var foods = new[]
            {
                make(1, FoodStatus.Published, VerificationStatus.Verified, category),
                make(2, FoodStatus.Draft, VerificationStatus.Verified, category),
                make(3, FoodStatus.Archived, VerificationStatus.Verified, category),
                make(4, FoodStatus.Published, VerificationStatus.Unverified, category),
                make(5, FoodStatus.Published, VerificationStatus.Verified, hidden),
                make(6, FoodStatus.Published, VerificationStatus.Verified, category)
            };
            var info = new[] { new FoodDietInfo { FoodId = 6, Origin = FoodOrigin.Plant, Allergens = Allergens.None }, new FoodDietInfo { FoodId = 2, Origin = FoodOrigin.Plant } };

            var result = MealPlanService.PlannerFoods(foods.AsQueryable(), info.AsQueryable()).ToList();

            CollectionAssert.AreEqual(new[] { 1, 6 }, result.Select(f => f.Id).ToList());
            Assert.AreEqual(90m, result[0].CaloriesPer100g);
            Assert.IsNull(result[0].FatPer100g, "a missing value stays missing");
            Assert.IsNull(result[0].Origin);
            Assert.IsNull(result[0].Allergens);
            Assert.AreEqual(FoodOrigin.Plant, result[1].Origin);
        }

        private static NutritionProfile Profile(VerificationStatus status, bool primary, decimal calories)
        {
            return new NutritionProfile { IsPrimary = primary, VerificationStatus = status, Source = new Source { ShortName = "Test" }, Values = { new NutrientValue { Nutrient = new Nutrient { Code = "ENERGY" }, Amount = calories } } };
        }

        // ----- Making a plan -----

        [TestMethod]
        public void Create_MeetsTheGoals_WithinTheLimitsOfEveryFood()
        {
            foreach (var goals in new[]
            {
                new PlanGoals { Calories = 1500 }, new PlanGoals { Calories = 2000, Protein = 70 }, new PlanGoals { Calories = 2400, Protein = 100 },
                new PlanGoals { Calories = 2000, Protein = 75, Carbohydrate = 270, Fat = 60 }
            })
            {
                var plan = MealPlanner.Create(Library(), goals, 7, 1);
                foreach (var day in plan.GroupBy(p => p.Day))
                {
                    var calories = PlanNutrient.Calories.SumOf(day).Amount.Value;
                    Assert.IsTrue(Math.Abs(calories - goals.Calories) <= goals.Calories * MealPlanner.Tolerance, "day " + day.Key + ": " + calories + " of " + goals.Calories);
                    Assert.IsTrue(goals.Protein == null || PlanNutrient.Protein.SumOf(day).Amount >= goals.Protein * 0.9m, "protein");
                    CollectionAssert.AreEquivalent(DietRules.Meals.ToList(), day.Select(p => p.Meal).Distinct().ToList());
                }

                Assert.AreEqual(7, plan.Select(p => p.Day).Distinct().Count());
                foreach (var item in plan)
                {
                    var limits = MealPlanner.Limits(item.Food);
                    Assert.IsTrue(item.Grams >= limits.Min && item.Grams <= limits.Max && item.Grams % 5 == 0, item.Food.CategorySlug + " " + item.Grams);
                }

                Assert.IsFalse(plan.GroupBy(p => new { p.Day, p.Meal, p.Food.Id }).Any(g => g.Count() > 1), "a food twice in one meal");
            }
        }

        [TestMethod]
        public void Create_IsRepeatable_AndVariesTheWeek()
        {
            var foods = Library();
            var goals = new PlanGoals { Calories = 2000, Protein = 70 };
            Func<int, string> make = seed => string.Join(";", MealPlanner.Create(foods, goals, 7, seed).Select(p => p.Day + "/" + p.Meal + "/" + p.Food.Id + "/" + p.Grams));
            Assert.AreEqual(make(5), make(5));
            Assert.AreNotEqual(make(5), make(6));

            var lunches = MealPlanner.Create(foods, goals, 7, 5).Where(p => p.Meal == MealType.Lunch).GroupBy(p => p.Day).Select(d => string.Join(",", d.Select(p => p.Food.Id))).Distinct().Count();
            Assert.IsTrue(lunches >= 5, "only " + lunches + " different lunches");
        }

        [TestMethod]
        public void Create_LeavesOutFoodsWithoutANeededValue()
        {
            var foods = Library();
            foods.Add(Food("fruits", null, 1, 10, 1));
            foods.Add(Food("fruits", 50, null, 10, 1));
            foods.Add(Food("fruits", 50, 1, 10, null));
            var bad = foods.Skip(foods.Count - 3).Select(f => f.Id).ToList();

            Assert.IsTrue(MealPlanner.HasNeededValues(foods.Last(), new PlanGoals { Calories = 2000, Protein = 60 }), "fat matters only with a fat goal");
            var plan = MealPlanner.Create(foods, new PlanGoals { Calories = 2000, Protein = 60, Fat = 60 }, 7, 3);
            Assert.IsFalse(plan.Any(p => bad.Contains(p.Food.Id)));
            Assert.AreEqual(0, MealPlanner.Create(foods.Where(f => bad.Contains(f.Id)).ToList(), new PlanGoals { Calories = 2000, Protein = 60, Fat = 60 }, 7, 3).Count);
        }

        [TestMethod]
        public void Create_WithFewFoods_StaysWithinLimitsInsteadOfForcingTheGoal()
        {
            Assert.AreEqual(0, MealPlanner.Create(new PlannerFood[0], new PlanGoals { Calories = 2000 }, 1, 1).Count);
            var plan = MealPlanner.Create(new[] { Food("fruits", 60, 1, 15, 0.2m) }, new PlanGoals { Calories = 2000 }, 1, 1);
            Assert.IsTrue(plan.Count > 0 && plan.All(p => p.Grams <= 250));
            Assert.IsTrue(PlanNutrient.Calories.SumOf(plan).Amount < 1000);
        }

        [TestMethod]
        public void Limits_KeepEnergyDenseFoodsSmall()
        {
            Assert.AreEqual(30, MealPlanner.Limits(Food("dairy-products", 720, 1, 0, 80)).Max); // butter-like
            Assert.AreEqual(80, MealPlanner.Limits(Food("dairy-products", 300, 20, 2, 24)).Max); // cheese-like
            Assert.AreEqual(40, MealPlanner.Limits(Food("dry-fruits-and-nuts", 600, 20, 20, 50)).Max);
            Assert.AreEqual(300, MealPlanner.Limits(Food("cereals-and-grains", 130, 3, 28, 0.3m, state: PreparationState.Cooked)).Max);
        }

        // ----- Replacing -----

        [TestMethod]
        public void SuggestMeals_LeavesOutThePresentFoods_AndKeepsTheDayOnTarget()
        {
            var foods = Library();
            var goals = new PlanGoals { Calories = 2000, Protein = 70 };
            var day = MealPlanner.Create(foods, goals, 1, 2);
            var now = day.Where(p => p.Meal == MealType.Dinner).Select(p => p.Food.Id).ToList();
            var rest = day.Where(p => p.Meal != MealType.Dinner).ToList();

            var options = MealPlanner.SuggestMeals(foods, MealType.Dinner, rest, goals, now, 3, 9);

            Assert.AreEqual(3, options.Count);
            Assert.AreEqual(9, options.SelectMany(o => o).Select(p => p.Food.Id).Distinct().Count(), "the three meals share no food");
            foreach (var option in options)
            {
                Assert.IsFalse(option.Any(p => now.Contains(p.Food.Id)));
                Assert.IsTrue(option.All(p => p.Meal == MealType.Dinner));
                Assert.AreEqual(2000.0, (double)PlanNutrient.Calories.SumOf(rest.Concat(option)).Amount.Value, 200);
                var again = MealPlanner.FillMeal(option.Select(p => p.Food).Reverse().ToList(), MealType.Dinner, rest, goals);
                CollectionAssert.AreEquivalent(option.Select(p => p.Food.Id + ":" + p.Grams).ToList(), again.Select(p => p.Food.Id + ":" + p.Grams).ToList(), "what is saved must be what was shown");
            }
        }

        [TestMethod]
        public void Alternatives_AreOfTheSameKind_WithAboutTheSameCalories()
        {
            var foods = Library();
            var grain = foods.First(f => f.CategorySlug == "cereals-and-grains");
            var item = Item(grain, 60);
            var skipped = foods.Last(f => f.CategorySlug == "cereals-and-grains");
            foods.Add(Food("cereals-and-grains", null, 5, 5, 5));

            var result = MealPlanner.Alternatives(grain, item, MealType.Lunch, foods, new[] { skipped.Id }, 8);

            Assert.AreEqual(2, result.Count);
            Assert.IsTrue(result.All(p => p.Food.CategorySlug == "cereals-and-grains" && Math.Abs(p.Calories.Value - item.Calories.Value) < 20));
            var pulse = foods.First(f => f.CategorySlug == "protein-foods");
            Assert.IsTrue(MealPlanner.Alternatives(pulse, Item(pulse, 50), MealType.Lunch, foods, new int[0], 20).Any(p => p.Food.CategorySlug == "meat-and-seafood"));
            Assert.AreEqual(0, MealPlanner.Alternatives(grain, Item(Food("cereals-and-grains", null, 1, 1, 1), 60), MealType.Lunch, foods, new int[0], 8).Count, "unknown calories cannot be matched");
        }

        [TestMethod]
        public void Problems_ShowFoodsThatNoLongerFit()
        {
            var ok = Food("fruits", 50, 1, 10, 0);
            var milk = Food("dairy-products", 60, 3, 5, 3, FoodOrigin.DairyOrHoney, Allergens.Milk);
            var gone = Food("fruits", 50, 1, 10, 0);
            var problems = MealPlanRules.Problems(new[] { Item(ok, 100, id: 1), Item(milk, 100, id: 2), Item(gone, 100, id: 3) }, new[] { ok, milk }.ToDictionary(f => f.Id), Prefers(DietType.Vegetarian, Allergens.Milk));

            Assert.AreEqual(2, problems.Count);
            Assert.AreEqual("It contains milk.", problems[2]);
            Assert.AreEqual(MealPlanRules.NoLongerPublic, problems[3]);
        }

        // ----- Shopping list -----

        [TestMethod]
        public void ShoppingLines_AddUpEachFood_ButKeepRawAndBoiledApart()
        {
            var rice = Food("cereals-and-grains", 350, 7, 78, 1);
            var apple = Food("fruits", 50, 1, 10, 0);
            var boiled = Item(rice, 200, 3);
            boiled.PreparationState = PreparationState.Boiled;
            var lines = MealPlanRules.ShoppingLines(new[] { Item(rice, 60), Item(rice, 75.5m, 1), boiled, Item(apple, 150, 1, MealType.Snack), Item(apple, 150, 1, MealType.Breakfast) }, new Dictionary<int, string> { { rice.Id, "Cereals" } });

            Assert.AreEqual(3, lines.Count);
            Assert.AreEqual(135.5m, lines.Single(l => l.FoodName == rice.Name && l.PreparationState == PreparationState.Raw).Grams);
            Assert.AreEqual(200m, lines.Single(l => l.PreparationState == PreparationState.Boiled).Grams);
            Assert.AreEqual(300m, lines.Single(l => l.FoodName == apple.Name).Grams);
            Assert.AreEqual("Other", lines.Single(l => l.FoodName == apple.Name).CategoryName);
            Assert.AreEqual(0, MealPlanRules.ShoppingLines(new MealPlanItem[0], new Dictionary<int, string>()).Count);
        }

        // ----- AI -----

        private sealed class FixedProvider : IAiProvider
        {
            public string Answer { get; set; }

            public AiErrorKind Error { get; set; }

            public AiRequest Request { get; private set; }

            public bool IsLocal { get; set; } = true;

            public Task<AiResponse> ChatAsync(AiRequest request, Func<string, Task> onText, CancellationToken cancel)
            {
                Request = request;
                return Task.FromResult(new AiResponse { Text = Answer ?? string.Empty, Error = Error });
            }
        }

        private static Task<MealSuggestion> Suggest(FixedProvider provider, IReadOnlyList<PlannerFood> foods, bool enabled = true)
        {
            var settings = AiServicesTests.Settings("Ai.Enabled", enabled ? "true" : "false");
            return new MealSuggestionService(settings, provider, new AiRequestLimiter(settings)).SuggestAsync(foods, MealType.Snack, new Actor("secret-user-id", "Secret Name", new string[0]), CancellationToken.None);
        }

        [TestMethod]
        public void AiReply_IsOnlyAcceptedAsAShortListOfNumbers()
        {
            var foods = Library().Take(10).ToList();
            CollectionAssert.AreEqual(new[] { foods[0].Id, foods[3].Id, foods[9].Id }, MealSuggestionService.Read(" 1, 4,10. ", foods).Select(f => f.Id).ToList());
            Assert.AreEqual(2, MealSuggestionService.Read("[2, 3]", foods).Count);
            foreach (var bad in new[] { null, "", "3", "3, 3", "0, 2", "2, 11", "1,2,3,4,5", "Rice and milk", "1, 2 with 200 g peanuts", "I suggest 1, 2", "1 2", "-1, 2", "1, 2\nThis is safe for you." })
            {
                Assert.IsNull(MealSuggestionService.Read(bad, foods), bad);
            }
        }

        [TestMethod]
        public async Task AiSuggestion_SendsOnlyFoodNames_AndReturnsOnlyListedFoods()
        {
            var foods = Library().Take(10).ToList();
            var provider = new FixedProvider { Answer = "2, 5" };
            var result = await Suggest(provider, foods);
            Assert.AreEqual(AiErrorKind.None, result.Error);
            Assert.AreEqual(2, result.Foods.Count);
            Assert.IsTrue(result.Foods.All(foods.Contains));

            var sent = string.Join("\n", provider.Request.Messages.Select(m => m.Content));
            Assert.IsTrue(provider.Request.ContainsPersonalData);
            Assert.IsFalse(sent.Contains("secret") || sent.Contains("Secret") || sent.Contains("allerg") || sent.Contains("kcal"));
            StringAssert.Contains(sent, "evening snack");
        }

        [TestMethod]
        public async Task AiSuggestion_FailsWithoutAFoodList()
        {
            var foods = Library().Take(10).ToList();
            var provider = new FixedProvider { Answer = "2, 5" };
            Assert.AreEqual(AiErrorKind.Disabled, (await Suggest(provider, foods, false)).Error);
            Assert.AreEqual(MealSuggestionService.TooFewFoods, (await Suggest(provider, foods.Take(1).ToList())).ErrorMessage);
            provider.IsLocal = false;
            Assert.IsNull((await Suggest(provider, foods)).Foods, "choices about diet and allergies stay on this computer");
            Assert.IsNull(provider.Request);

            provider.IsLocal = true;
            provider.Answer = "Eat 200 g of peanuts";
            Assert.AreEqual(AiErrorKind.BadResponse, (await Suggest(provider, foods)).Error);
            provider.Error = AiErrorKind.Unavailable;
            var failed = await Suggest(provider, foods);
            Assert.IsNull(failed.Foods);
            Assert.IsFalse(failed.ErrorMessage.Contains("peanuts"));
        }
    }
}
