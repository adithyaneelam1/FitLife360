using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Diet;
using FitLife360.Services.Tracking;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// The Diet Planner against SQL Server; needs the migration AddDietPlanner. Every test runs in a
    /// transaction that is rolled back, and the people are made-up user ids: no account is created.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    [TestCategory("DietPlannerDatabase")]
    public class DietPlannerIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _key;
        private Actor _me, _other, _admin;

        private static DateTime Today => TrackingRules.Today;

        private MealPlanService Plans => new MealPlanService(_db);

        private FoodDietService FoodDiet => new FoodDietService(_db);

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _key = Guid.NewGuid().ToString("N").Substring(0, 8);
            _me = new Actor("me-" + _key, "me", new[] { RoleNames.Member });
            _other = new Actor("other-" + _key, "other", new[] { RoleNames.Member });
            _admin = new Actor("admin-" + _key, "admin", new[] { RoleNames.Admin });
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private static string V(byte[] version) => Convert.ToBase64String(version);

        private static void Ok(OperationResult result) => Assert.IsTrue(result.Succeeded, string.Join(" ", result.Errors));

        private static void Fails(OperationErrorKind kind, OperationResult result)
        {
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(kind, result.ErrorKind, string.Join(" ", result.Errors));
        }

        private Food AddFood(string category, decimal calories, decimal protein, FoodOrigin? origin = FoodOrigin.Plant, Allergens allergens = Allergens.None, FoodStatus status = FoodStatus.Published, VerificationStatus verification = VerificationStatus.Verified, bool withFat = true)
        {
            var name = "ZqFood " + Guid.NewGuid().ToString("N").Substring(0, 8);
            var food = new Food { Name = name, Slug = name.ToLowerInvariant().Replace(' ', '-'), Status = status, FoodCategoryId = _db.FoodCategories.Single(c => c.Slug == category).Id };
            var profile = new NutritionProfile { Food = food, SourceId = _db.Sources.First().Id, SourceReference = "test", IsPrimary = true, VerificationStatus = verification };
            Action<string, decimal> add = (code, amount) => profile.Values.Add(new NutrientValue { NutrientId = _db.Nutrients.Single(n => n.Code == code).Id, Amount = amount });
            add("ENERGY", calories);
            add("PROTEIN", protein);
            add("CARBOHYDRATE", 20);
            if (withFat)
            {
                add("FAT_TOTAL", 5);
            }

            food.NutritionProfiles.Add(profile);
            _db.Foods.Add(food);
            _db.SaveChanges();
            if (origin.HasValue)
            {
                _db.FoodDietInfo.Add(new FoodDietInfo { FoodId = food.Id, Origin = origin.Value, Allergens = allergens, Basis = "test", ConfirmedByUserId = _admin.UserId, ConfirmedAtUtc = DateTime.UtcNow });
                _db.SaveChanges();
            }

            return food;
        }

        private void AddLibrary()
        {
            for (var i = 0; i < 3; i++)
            {
                AddFood("cereals-and-grains", 340 + i, 9);
                AddFood("protein-foods", 330 + i, 21);
                AddFood("vegetables", 25 + i, 2);
                AddFood("fruits", 60 + i, 1);
                AddFood("dairy-products", 62 + i, 3, FoodOrigin.DairyOrHoney, Allergens.Milk);
                AddFood("dry-fruits-and-nuts", 580 + i, 20, FoodOrigin.Plant, Allergens.TreeNuts);
            }
        }

        private static MealPlanInput Input(int days = 1) => new MealPlanInput { Days = days, StartsOn = Today, DailyCalories = 2000, DailyProteinGrams = 60, IsHealthyAdult = true };

        private async Task<MealPlanView> CreateAsync(Actor actor, DietType diet = DietType.Vegetarian, int days = 1)
        {
            if (await Plans.GetPreferencesAsync(actor) == null)
            {
                Ok(await Plans.SavePreferencesAsync(new DietPreferencesInput { Diet = diet }, actor));
            }

            var result = await Plans.CreateAsync(Input(days), actor, 1);
            Ok(result);
            return await Plans.GetAsync(result.Value, actor);
        }

        [TestMethod]
        public async Task Create_NeedsChoicesAndTheHealthQuestion_AndUsesOnlyEligibleFoods()
        {
            AddLibrary();
            var meat = AddFood("meat-and-seafood", 120, 22, FoodOrigin.MeatOrFish);
            var draft = AddFood("fruits", 50, 1, status: FoodStatus.Draft);
            var unverified = AddFood("fruits", 50, 1, verification: VerificationStatus.Unverified);
            var notConfirmed = AddFood("fruits", 50, 1, origin: null);

            Fails(OperationErrorKind.Validation, await Plans.CreateAsync(Input(), _me));
            Ok(await Plans.SavePreferencesAsync(new DietPreferencesInput { Diet = DietType.Vegetarian, Allergens = new[] { Allergens.TreeNuts } }, _me));
            var unanswered = Input();
            unanswered.IsHealthyAdult = false;
            CollectionAssert.Contains((await Plans.CreateAsync(unanswered, _me)).Errors.ToList(), MealPlanService.NotForEveryone);
            Fails(OperationErrorKind.Forbidden, await Plans.CreateAsync(Input(), null));

            var created = await Plans.CreateAsync(Input(7), _me, 1);
            Ok(created);
            var view = await Plans.GetAsync(created.Value, _me);
            var used = view.Plan.Items.Select(i => i.FoodId).ToList();
            foreach (var food in new[] { meat, draft, unverified, notConfirmed })
            {
                CollectionAssert.DoesNotContain(used, food.Id);
            }

            var nuts = _db.FoodDietInfo.Where(i => (i.Allergens & Allergens.TreeNuts) != 0).Select(i => i.FoodId).ToList();
            Assert.IsFalse(used.Intersect(nuts).Any());
            Assert.AreEqual(0, view.Problems.Count);
            Assert.AreEqual(7, view.Plan.Items.Select(i => i.Day).Distinct().Count());
        }

        [TestMethod]
        public async Task Plans_AreInvisibleToEveryoneElse_IncludingAdmins()
        {
            AddLibrary();
            var view = await CreateAsync(_me);
            var plan = view.Plan;
            var version = V(plan.RowVersion);
            var item = plan.Items.First();
            foreach (var stranger in new[] { _other, _admin, null })
            {
                Assert.IsNull(await Plans.GetAsync(plan.Id, stranger));
                Assert.IsNull(await Plans.GetShoppingListAsync(plan.Id, stranger));
                Assert.IsNull(await Plans.CompareWithDiaryAsync(plan.Id, stranger));
                Assert.IsNull(await Plans.GetPreferencesAsync(stranger));
                Assert.AreEqual(0, (await Plans.ListAsync(stranger, 1)).TotalCount);
                var food = new PlanFoodInput { FoodId = item.FoodId, Grams = 50, Day = 0, RowVersion = version };
                Fails(OperationErrorKind.NotFound, await Plans.AddFoodAsync(plan.Id, food, stranger));
                Fails(OperationErrorKind.NotFound, await Plans.ChangeFoodAsync(plan.Id, item.Id, food, stranger));
                Fails(OperationErrorKind.NotFound, await Plans.RemoveFoodAsync(plan.Id, item.Id, version, stranger));
                Fails(OperationErrorKind.NotFound, await Plans.ReplaceMealAsync(plan.Id, new PlanMealInput { RowVersion = version }, new[] { item.FoodId }, MealItemSource.Planner, stranger));
                Fails(OperationErrorKind.NotFound, await Plans.UpdateAsync(plan.Id, new MealPlanDetailsInput { Name = "x", StartsOn = Today, RowVersion = version }, stranger));
                Fails(OperationErrorKind.NotFound, await Plans.DeleteAsync(plan.Id, version, stranger));
            }

            // An item of another person's plan cannot be reached through one's own plan.
            var mine = await CreateAsync(_other);
            Fails(OperationErrorKind.NotFound, await Plans.RemoveFoodAsync(mine.Plan.Id, item.Id, V(mine.Plan.RowVersion), _other));
            Assert.AreEqual(plan.Items.Count, (await Plans.GetAsync(plan.Id, _me)).Plan.Items.Count);
        }

        [TestMethod]
        public async Task Foods_CanBeAddedChangedAndRemoved_WithTheVersionOfThePlan()
        {
            AddLibrary();
            var fruit = AddFood("fruits", 80, 1, withFat: false);
            var milk = _db.FoodDietInfo.First(i => i.Allergens == Allergens.Milk).FoodId;
            var view = await CreateAsync(_me, DietType.Vegan);
            var version = V(view.Plan.RowVersion);

            Fails(OperationErrorKind.Validation, await Plans.AddFoodAsync(view.Plan.Id, new PlanFoodInput { FoodId = milk, Grams = 100, RowVersion = version }, _me));
            Fails(OperationErrorKind.NotFound, await Plans.AddFoodAsync(view.Plan.Id, new PlanFoodInput { FoodId = fruit.Id, Grams = 100, Day = 1, RowVersion = version }, _me));
            Ok(await Plans.AddFoodAsync(view.Plan.Id, new PlanFoodInput { FoodId = fruit.Id, Grams = 120.25m, Meal = MealType.Snack, RowVersion = version }, _me));
            Fails(OperationErrorKind.Conflict, await Plans.AddFoodAsync(view.Plan.Id, new PlanFoodInput { FoodId = fruit.Id, Grams = 100, RowVersion = version }, _me));

            view = await Plans.GetAsync(view.Plan.Id, _me);
            var added = view.Plan.Items.Single(i => i.FoodId == fruit.Id && i.Source == MealItemSource.Own);
            Assert.AreEqual(120.3m, added.Grams);
            Assert.AreEqual(80m, added.CaloriesPer100g);
            Assert.IsNull(added.Fat);
            Ok(await Plans.ChangeFoodAsync(view.Plan.Id, added.Id, new PlanFoodInput { FoodId = fruit.Id, Grams = 90, RowVersion = V(view.Plan.RowVersion) }, _me));
            view = await Plans.GetAsync(view.Plan.Id, _me);
            Assert.AreEqual(90m, view.Plan.Items.Single(i => i.Id == added.Id).Grams);
            Assert.AreEqual(MealType.Snack, view.Plan.Items.Single(i => i.Id == added.Id).Meal);
            Ok(await Plans.RemoveFoodAsync(view.Plan.Id, added.Id, V(view.Plan.RowVersion), _me));
            view = await Plans.GetAsync(view.Plan.Id, _me);
            Assert.IsFalse(view.Plan.Items.Any(i => i.Id == added.Id));
        }

        [TestMethod]
        public async Task Meals_AreReplaced_WithTheAmountsThatWereShown()
        {
            AddLibrary();
            var view = await CreateAsync(_me);
            var others = view.Plan.Items.Where(i => i.Meal != MealType.Lunch).Select(i => i.Id).OrderBy(i => i).ToList();
            var option = (await Plans.SuggestMealsAsync(view, 0, MealType.Lunch, 3, 1)).First();
            var input = new PlanMealInput { Meal = MealType.Lunch, RowVersion = V(view.Plan.RowVersion) };

            Fails(OperationErrorKind.Validation, await Plans.ReplaceMealAsync(view.Plan.Id, input, new int[0], MealItemSource.Planner, _me));
            Fails(OperationErrorKind.Validation, await Plans.ReplaceMealAsync(view.Plan.Id, input, new[] { AddFood("meat-and-seafood", 120, 20, FoodOrigin.MeatOrFish).Id }, MealItemSource.Planner, _me));
            Ok(await Plans.ReplaceMealAsync(view.Plan.Id, input, option.Select(p => p.Food.Id).ToList(), MealItemSource.Ai, _me));

            view = await Plans.GetAsync(view.Plan.Id, _me);
            var lunch = view.In(0, MealType.Lunch).ToList();
            CollectionAssert.AreEquivalent(option.Select(p => p.Food.Id + ":" + (int)p.Grams).ToList(), lunch.Select(i => i.FoodId + ":" + (int)i.Grams).ToList());
            Assert.IsTrue(lunch.All(i => i.Source == MealItemSource.Ai));
            CollectionAssert.AreEqual(others, view.Plan.Items.Where(i => i.Meal != MealType.Lunch).Select(i => i.Id).OrderBy(i => i).ToList());
            Assert.IsTrue((await Plans.GetAlternativesAsync(view, lunch[0])).All(a => a.Food.Id != lunch[0].FoodId));
        }

        [TestMethod]
        public async Task SavedPlan_WarnsAfterAChange_AndKeepsItsValues()
        {
            AddLibrary();
            var view = await CreateAsync(_me);
            var first = view.Plan.Items.First();
            var calories = first.CaloriesPer100g;
            var preferences = await Plans.GetPreferencesAsync(_me);
            Ok(await Plans.SavePreferencesAsync(new DietPreferencesInput { Diet = DietType.Vegetarian, NewLeftOutFoodId = first.FoodId, RowVersion = V(preferences.RowVersion) }, _me));
            Fails(OperationErrorKind.Conflict, await Plans.SavePreferencesAsync(new DietPreferencesInput { Diet = DietType.Vegan, RowVersion = V(preferences.RowVersion) }, _me));
            view = await Plans.GetAsync(view.Plan.Id, _me);
            Assert.IsTrue(view.Problems.ContainsKey(first.Id));

            var food = await _db.Foods.FindAsync(first.FoodId);
            food.Status = FoodStatus.Draft;
            await _db.SaveChangesAsync();
            view = await Plans.GetAsync(view.Plan.Id, _me);
            Assert.AreEqual(MealPlanRules.NoLongerPublic, view.Problems[first.Id]);
            Assert.AreEqual(calories, view.Plan.Items.Single(i => i.Id == first.Id).CaloriesPer100g);

            // Empty list: the food is no longer left out.
            preferences = await Plans.GetPreferencesAsync(_me);
            Assert.AreEqual(1, preferences.LeftOutFoods.Count);
            Ok(await Plans.SavePreferencesAsync(new DietPreferencesInput { Diet = DietType.Vegetarian, RowVersion = V(preferences.RowVersion) }, _me));
            Assert.AreEqual(0, (await Plans.GetPreferencesAsync(_me)).LeftOutFoods.Count);
        }

        [TestMethod]
        public async Task ShoppingListDiaryAndDelete_UseOnlyTheOwnRecords()
        {
            AddLibrary();
            var view = await CreateAsync(_me, days: 7);
            var plan = view.Plan;
            var list = await Plans.GetShoppingListAsync(plan.Id, _me);
            Assert.AreEqual(plan.Items.Sum(i => i.Grams), list.Lines.Sum(l => l.Grams));
            Assert.IsTrue(list.Lines.All(l => l.CategoryName != "Other"));

            var foodId = plan.Items.First().FoodId;
            foreach (var person in new[] { _me, _other })
            {
                Ok(await new FoodDiaryService(_db).AddAsync(new FoodLogInput { FoodId = foodId, LoggedOn = Today, Meal = MealType.Lunch, Grams = 100 }, person));
            }

            var comparison = await Plans.CompareWithDiaryAsync(plan.Id, _me);
            Assert.AreEqual(1, comparison.Days[0].Eaten.Count);
            Assert.IsNotNull(comparison.Days[0].Difference(PlanNutrient.Calories));
            Assert.AreEqual(0, comparison.Days[1].Eaten.Count);

            Fails(OperationErrorKind.Validation, await Plans.UpdateAsync(plan.Id, new MealPlanDetailsInput { Name = " ", StartsOn = Today, RowVersion = V(plan.RowVersion) }, _me));
            Ok(await Plans.UpdateAsync(plan.Id, new MealPlanDetailsInput { Name = "My week", StartsOn = Today.AddDays(1), RowVersion = V(plan.RowVersion) }, _me));
            Fails(OperationErrorKind.Conflict, await Plans.DeleteAsync(plan.Id, V(plan.RowVersion), _me));
            var latest = (await Plans.GetAsync(plan.Id, _me)).Plan;
            Assert.AreEqual("My week", latest.Name);
            Ok(await Plans.DeleteAsync(plan.Id, V(latest.RowVersion), _me));
            Assert.IsNull(await Plans.GetAsync(plan.Id, _me));
            Assert.AreEqual(0, _db.MealPlanItems.Count(i => i.MealPlanId == plan.Id));
            Assert.AreEqual(1, _db.FoodLogEntries.Count(e => e.UserId == _me.UserId), "the diary stays");
        }

        [TestMethod]
        public async Task OnlyAdmins_ConfirmDietInformation_AndTheFoodIsNotChanged()
        {
            var food = AddFood("fruits", 50, 1, origin: null, status: FoodStatus.Draft);
            var version = V(food.RowVersion);
            var input = new FoodDietInput { Origin = FoodOrigin.Plant, Allergens = new List<Allergens> { Allergens.Soy }, Basis = "Label" };
            Fails(OperationErrorKind.Forbidden, await FoodDiet.ConfirmAsync(food.Id, input, new Actor("editor", "editor", new[] { RoleNames.FoodEditor })));
            Fails(OperationErrorKind.Forbidden, await FoodDiet.ConfirmAsync(food.Id, input, _me));
            Fails(OperationErrorKind.Validation, await FoodDiet.ConfirmAsync(food.Id, new FoodDietInput { Origin = FoodOrigin.Plant }, _admin));
            Ok(await FoodDiet.ConfirmAsync(food.Id, input, _admin));
            Fails(OperationErrorKind.Conflict, await FoodDiet.ConfirmAsync(food.Id, input, _admin));

            var info = await FoodDiet.GetAsync(food.Id);
            Assert.AreEqual(Allergens.Soy, info.Allergens);
            Assert.AreEqual(1, _db.FoodAuditLog.Count(a => a.FoodId == food.Id && a.Action == FoodAuditAction.DietInfoConfirmed));
            var stored = _db.Foods.AsNoTracking().Single(f => f.Id == food.Id);
            Assert.AreEqual(version, V(stored.RowVersion));
            Assert.AreEqual(FoodStatus.Draft, stored.Status);
            Assert.AreEqual(1, (await FoodDiet.ListAsync(food.Name, false, 1)).TotalCount);
            Assert.AreEqual(0, (await FoodDiet.ListAsync(food.Name, true, 1)).TotalCount);
        }
    }
}
