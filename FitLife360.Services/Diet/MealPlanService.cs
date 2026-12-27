using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Foods;
using FitLife360.Services.Tracking;

namespace FitLife360.Services.Diet
{
    /// <summary>
    /// A person's diet choices and meal plans. Private like the tracking records: every read and write
    /// starts from Mine. Every change to a plan carries the version of the whole plan.
    /// </summary>
    public class MealPlanService : TrackingServiceBase
    {
        public const string NoFoods = "The food library has no published foods with verified nutrition yet, so no plan can be made.";

        public const string NoFittingFoods = "No published food fits your choices and has all the values this plan needs. Foods whose origin and allergens are not confirmed are left out.";

        public const string NotForEveryone =
            "The planner only makes plans for healthy adults. If you are under 18, pregnant or breastfeeding, or have a medical condition or an eating disorder, please ask a doctor or a registered dietitian for a plan that is right for you.";

        public const string ChooseFirst = "Choose your diet and allergies first.";

        private const int MaxPlans = 50;
        private const int MaxFoodsPerMeal = 10;
        private const int MaxLeftOut = 200;
        private const int MaxDaysAhead = 365;
        private const string CarbohydrateCode = "CARBOHYDRATE";
        private const string FatCode = "FAT_TOTAL";

        public MealPlanService(FitLife360DbContext db)
            : base(db)
        {
        }

        // ----- Choices -----

        /// <summary>Null until the person has saved them.</summary>
        public Task<DietPreferences> GetPreferencesAsync(Actor actor)
        {
            return Mine<DietPreferences>(actor).AsNoTracking().Include(p => p.LeftOutFoods).SingleOrDefaultAsync();
        }

        public async Task<OperationResult> SavePreferencesAsync(DietPreferencesInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            var errors = Check(input);
            if (!auth.Succeeded || errors.Count > 0)
            {
                return auth.Succeeded ? OperationResult.Invalid(errors) : auth;
            }

            var preferences = await Mine<DietPreferences>(actor).Include(p => p.LeftOutFoods).SingleOrDefaultAsync();
            if (preferences == null)
            {
                preferences = Db.DietPreferences.Add(new DietPreferences { UserId = actor.UserId });
            }
            else
            {
                var version = CheckVersion(preferences, preferences.RowVersion, input.RowVersion);
                if (!version.Succeeded)
                {
                    return version;
                }
            }

            var wanted = (input.LeftOutFoodIds ?? new List<int>()).Intersect(preferences.LeftOutFoods.Select(f => f.FoodId)).ToList();
            if (input.NewLeftOutFoodId is int added && !wanted.Contains(added))
            {
                if (!await PublicFoodQueries.PublicFoods(Db).AnyAsync(f => f.Id == added))
                {
                    return OperationResult.Invalid("This food is not available.");
                }

                wanted.Add(added);
            }

            if (wanted.Count > MaxLeftOut)
            {
                return OperationResult.Invalid("At most " + MaxLeftOut + " foods can be left out.");
            }

            preferences.Diet = input.Diet.Value;
            preferences.Allergens = DietRules.Join(input.Allergens);
            preferences.UpdatedAtUtc = DateTime.UtcNow; // a new version also when only the left-out foods change
            Db.Set<DietLeftOutFood>().RemoveRange(preferences.LeftOutFoods.Where(f => !wanted.Contains(f.FoodId)).ToList());
            foreach (var id in wanted.Except(preferences.LeftOutFoods.Select(f => f.FoodId)).ToList())
            {
                preferences.LeftOutFoods.Add(new DietLeftOutFood { FoodId = id });
            }

            return await SaveChangesAsync();
        }

        /// <summary>Every public food, with its verified values and what an Admin confirmed about it.</summary>
        public async Task<IReadOnlyList<PlannerFood>> ListPublicFoodsAsync() => await PlannerFoods(Db.Foods.AsNoTracking(), Db.FoodDietInfo).ToListAsync();

        /// <summary>The foods this person may choose from.</summary>
        public async Task<FoodChoice> GetChoiceAsync(DietPreferences preferences)
        {
            var all = await ListPublicFoodsAsync();
            var checkedFoods = all.Select(f => new { Food = f, WhyNot = DietRules.WhyNot(f, preferences) }).ToList();
            return new FoodChoice
            {
                PublicFoods = all.Count,
                Foods = checkedFoods.Where(f => f.WhyNot == null).Select(f => f.Food).ToList(),
                NotConfirmed = checkedFoods.Count(f => f.WhyNot == DietRules.NotConfirmed)
            };
        }

        /// <summary>Leaves out every food that is not public.</summary>
        public static IQueryable<PlannerFood> PlannerFoods(IQueryable<Food> foods, IQueryable<FoodDietInfo> dietInfo)
        {
            return from f in PublicFoodQueries.OnlyPublic(foods)
                   from p in f.NutritionProfiles
                   where p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified
                   join i in dietInfo on f.Id equals i.FoodId into infos
                   from info in infos.DefaultIfEmpty()
                   orderby f.Name
                   select new PlannerFood
                   {
                       Id = f.Id,
                       Name = f.Name,
                       Slug = f.Slug,
                       CategoryName = f.FoodCategory.Name,
                       CategorySlug = f.FoodCategory.Slug,
                       PreparationState = p.PreparationState,
                       SourceShortName = p.Source.ShortName,
                       CaloriesPer100g = p.Values.Where(v => v.Nutrient.Code == FoodSearchService.EnergyCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                       ProteinPer100g = p.Values.Where(v => v.Nutrient.Code == FoodSearchService.ProteinCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                       CarbohydratePer100g = p.Values.Where(v => v.Nutrient.Code == CarbohydrateCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                       FatPer100g = p.Values.Where(v => v.Nutrient.Code == FatCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                       Origin = info == null ? null : (FoodOrigin?)info.Origin,
                       Allergens = info == null ? null : (Allergens?)info.Allergens
                   };
        }

        // ----- Plans -----

        public Task<PagedResult<MealPlan>> ListAsync(Actor actor, int page)
        {
            return PageAsync(Mine<MealPlan>(actor).AsNoTracking().OrderByDescending(p => p.StartsOn).ThenByDescending(p => p.Id), page);
        }

        /// <summary>Null when it is not the person's own plan.</summary>
        public async Task<MealPlanView> GetAsync(int id, Actor actor)
        {
            var plan = await FindWithItemsAsync(id, actor, false);
            if (plan == null)
            {
                return null;
            }

            var preferences = await GetPreferencesAsync(actor) ?? new DietPreferences { Diet = DietType.NonVegetarian };
            var foods = (await ListPublicFoodsAsync()).ToDictionary(f => f.Id);
            return new MealPlanView { Plan = plan, Preferences = preferences, Problems = MealPlanRules.Problems(plan.Items, foods, preferences) };
        }

        /// <summary>The goals of the person's profile, as a start for a new plan.</summary>
        public async Task<MealPlanInput> NewPlanAsync(Actor actor)
        {
            var goals = await MyProfileAsync(actor);
            return new MealPlanInput { Days = 7, StartsOn = TrackingRules.Today, DailyCalories = goals.DailyCalories, DailyProteinGrams = goals.DailyProteinGrams };
        }

        public async Task<OperationResult<int>> CreateAsync(MealPlanInput input, Actor actor, int? seed = null)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var errors = Check(input);
            if (input != null && input.Days != 1 && input.Days != 7)
            {
                errors.Add("Choose one day or one week.");
            }

            errors.AddRange(DateErrors(input?.StartsOn));
            if (input != null && !input.IsHealthyAdult)
            {
                errors.Add(NotForEveryone);
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors.Distinct());
            }

            var preferences = await GetPreferencesAsync(actor);
            if (preferences == null)
            {
                return OperationResult<int>.Invalid(ChooseFirst);
            }

            if (await Mine<MealPlan>(actor).CountAsync() >= MaxPlans)
            {
                return OperationResult<int>.Invalid("You have " + MaxPlans + " plans. Delete one first.");
            }

            var plan = new MealPlan
            {
                UserId = actor.UserId,
                StartsOn = input.StartsOn.Value.Date,
                Days = input.Days.Value,
                Name = (input.Days == 1 ? "Day plan, " : "Week from ") + input.StartsOn.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture),
                DailyCalories = input.DailyCalories.Value,
                DailyProteinGrams = input.DailyProteinGrams,
                DailyCarbohydrateGrams = input.DailyCarbohydrateGrams,
                DailyFatGrams = input.DailyFatGrams
            };
            var choice = await GetChoiceAsync(preferences);
            var foods = MealPlanner.Create(choice.Foods, PlanGoals.Of(plan), plan.Days, seed ?? Environment.TickCount);
            if (foods.Count == 0)
            {
                return OperationResult<int>.Invalid(choice.PublicFoods == 0 ? NoFoods : NoFittingFoods);
            }

            foreach (var food in foods)
            {
                plan.Items.Add(NewItem(food, food.Day, MealItemSource.Planner));
            }

            Db.MealPlans.Add(plan);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(plan.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int id, MealPlanDetailsInput input, Actor actor)
        {
            var found = await FindMineAsync<MealPlan>(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var errors = Check(input);
            if (input?.StartsOn != found.Value.StartsOn) // an old plan can still be renamed
            {
                errors.AddRange(DateErrors(input?.StartsOn));
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            found.Value.Name = input.Name.Trim();
            found.Value.StartsOn = input.StartsOn.Value.Date;
            return await SaveChangesAsync();
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor) => DeleteMineAsync<MealPlan>(id, rowVersion, actor);

        // ----- Foods in a plan -----

        public Task<OperationResult> AddFoodAsync(int id, PlanFoodInput input, Actor actor)
        {
            return ChangeAsync(id, input, actor, async plan =>
            {
                if (plan.Items.Count(i => i.Day == input.Day && i.Meal == input.Meal) >= MaxFoodsPerMeal)
                {
                    return OperationResult.Invalid("A meal can have at most " + MaxFoodsPerMeal + " foods.");
                }

                var food = await FindFoodAsync(input.FoodId.Value, actor);
                if (food.Succeeded)
                {
                    plan.Items.Add(NewItem(new PlannedFood(food.Value, OneDecimal(input.Grams.Value), input.Meal), input.Day, MealItemSource.Own));
                }

                return food;
            });
        }

        /// <summary>Changes the amount, or puts another food in its place. The day and the meal stay.</summary>
        public Task<OperationResult> ChangeFoodAsync(int id, int itemId, PlanFoodInput input, Actor actor)
        {
            return ChangeAsync(id, input, actor, async plan =>
            {
                var item = plan.Items.SingleOrDefault(i => i.Id == itemId);
                if (item == null)
                {
                    return OperationResult.NotFound("Record not found.");
                }

                if (input.FoodId == item.FoodId)
                {
                    item.Grams = OneDecimal(input.Grams.Value);
                    return OperationResult.Success();
                }

                var food = await FindFoodAsync(input.FoodId.Value, actor);
                if (food.Succeeded)
                {
                    Apply(item, new PlannedFood(food.Value, OneDecimal(input.Grams.Value), item.Meal), MealItemSource.Own);
                }

                return food;
            });
        }

        public Task<OperationResult> RemoveFoodAsync(int id, int itemId, string rowVersion, Actor actor)
        {
            return ChangeAsync(id, new PlanMealInput { RowVersion = rowVersion }, actor, plan =>
            {
                var item = plan.Items.SingleOrDefault(i => i.Id == itemId);
                if (item == null)
                {
                    return Task.FromResult(OperationResult.NotFound("Record not found."));
                }

                Db.MealPlanItems.Remove(item);
                return Task.FromResult(OperationResult.Success());
            });
        }

        /// <summary>Other foods of the same kind that this person may have.</summary>
        public async Task<IReadOnlyList<PlannedFood>> GetAlternativesAsync(MealPlanView view, MealPlanItem item)
        {
            var food = (await ListPublicFoodsAsync()).SingleOrDefault(f => f.Id == item.FoodId)
                ?? new PlannerFood { Id = item.FoodId, CategorySlug = await Db.Foods.Where(f => f.Id == item.FoodId).Select(f => f.FoodCategory.Slug).SingleAsync() };
            var choice = await GetChoiceAsync(view.Preferences);
            return MealPlanner.Alternatives(food, item, item.Meal, choice.Foods, view.In(item.Day, item.Meal).Select(i => i.FoodId).ToList(), 8);
        }

        /// <summary>Other ways to fill a meal that bring the day close to its goals.</summary>
        public async Task<IReadOnlyList<IReadOnlyList<PlannedFood>>> SuggestMealsAsync(MealPlanView view, int day, MealType meal, int count, int seed)
        {
            var choice = await GetChoiceAsync(view.Preferences);
            return MealPlanner.SuggestMeals(choice.Foods, meal, RestOfDay(view.Plan, day, meal), PlanGoals.Of(view.Plan), view.In(day, meal).Select(i => i.FoodId).ToList(), count, seed);
        }

        /// <summary>The foods an AI may choose from for this meal; the present ones are left out.</summary>
        public async Task<IReadOnlyList<PlannerFood>> GetMealCandidatesAsync(MealPlanView view, int day, MealType meal)
        {
            var now = view.In(day, meal).Select(i => i.FoodId).ToList();
            return MealPlanner.CandidatesFor((await GetChoiceAsync(view.Preferences)).Foods, meal, PlanGoals.Of(view.Plan)).Where(f => !now.Contains(f.Id)).ToList();
        }

        public static IReadOnlyList<PlannedFood> FillMeal(MealPlan plan, int day, MealType meal, IReadOnlyList<PlannerFood> foods) => MealPlanner.FillMeal(foods, meal, RestOfDay(plan, day, meal), PlanGoals.Of(plan));

        /// <summary>Replaces a whole meal. Only the foods come from outside; they are checked again and the amounts are worked out here.</summary>
        public Task<OperationResult> ReplaceMealAsync(int id, PlanMealInput input, IReadOnlyCollection<int> foodIds, MealItemSource source, Actor actor)
        {
            return ChangeAsync(id, input, actor, async plan =>
            {
                var ids = (foodIds ?? new int[0]).Distinct().ToList();
                if (ids.Count == 0 || ids.Count > MaxFoodsPerMeal)
                {
                    return OperationResult.Invalid("Choose a meal.");
                }

                var foods = new List<PlannerFood>();
                foreach (var foodId in ids)
                {
                    var food = await FindFoodAsync(foodId, actor);
                    if (!food.Succeeded)
                    {
                        return food;
                    }

                    if (!MealPlanner.HasNeededValues(food.Value, PlanGoals.Of(plan)))
                    {
                        return OperationResult.Invalid(food.Value.Name + " does not have all the values this plan needs.");
                    }

                    foods.Add(food.Value);
                }

                var planned = FillMeal(plan, input.Day, input.Meal, foods);
                Db.MealPlanItems.RemoveRange(plan.Items.Where(i => i.Day == input.Day && i.Meal == input.Meal).ToList());
                foreach (var food in planned)
                {
                    plan.Items.Add(NewItem(food, input.Day, source));
                }

                return OperationResult.Success();
            });
        }

        // ----- Shopping list and food diary -----

        /// <summary>Null when it is not the person's own plan.</summary>
        public async Task<ShoppingList> GetShoppingListAsync(int id, Actor actor)
        {
            var plan = await FindWithItemsAsync(id, actor, false);
            if (plan == null)
            {
                return null;
            }

            var ids = plan.Items.Select(i => i.FoodId).Distinct().ToList();
            var categories = await Db.Foods.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.FoodCategory.Name);
            return new ShoppingList { Plan = plan, Lines = MealPlanRules.ShoppingLines(plan.Items, categories) };
        }

        /// <summary>Null when it is not the person's own plan. The diary is the same person's.</summary>
        public async Task<PlanDiaryComparison> CompareWithDiaryAsync(int id, Actor actor)
        {
            var plan = await FindWithItemsAsync(id, actor, false);
            if (plan == null)
            {
                return null;
            }

            var end = plan.StartsOn.AddDays(plan.Days);
            var diary = await Mine<FoodLogEntry>(actor).AsNoTracking().Where(e => e.LoggedOn >= plan.StartsOn && e.LoggedOn < end).ToListAsync();
            return new PlanDiaryComparison { Plan = plan, Days = MealPlanRules.Compare(plan, diary), Today = TrackingRules.Today };
        }

        // ---------------------------------------------------------------------

        private Task<MealPlan> FindWithItemsAsync(int id, Actor actor, bool forChange)
        {
            var plans = Mine<MealPlan>(actor).Include(p => p.Items);
            return (forChange ? plans : plans.AsNoTracking()).SingleOrDefaultAsync(p => p.Id == id);
        }

        /// <summary>Loads the person's own plan, checks its version, runs the change and gives the plan a new version.</summary>
        private async Task<OperationResult> ChangeAsync(int id, PlanMealInput input, Actor actor, Func<MealPlan, Task<OperationResult>> change)
        {
            var plan = await FindWithItemsAsync(id, actor, true);
            if (plan == null)
            {
                return OperationResult.NotFound("Record not found.");
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            if (input.Day < 0 || input.Day >= plan.Days)
            {
                return OperationResult.NotFound("Record not found.");
            }

            var version = CheckVersion(plan, plan.RowVersion, input.RowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            var result = await change(plan);
            if (!result.Succeeded)
            {
                return result;
            }

            plan.UpdatedAtUtc = DateTime.UtcNow; // the items have no version of their own
            return await SaveChangesAsync();
        }

        /// <summary>A public food that fits the person's diet and allergies; the reason otherwise.</summary>
        private async Task<OperationResult<PlannerFood>> FindFoodAsync(int foodId, Actor actor)
        {
            var food = await PlannerFoods(Db.Foods.AsNoTracking().Where(f => f.Id == foodId), Db.FoodDietInfo).SingleOrDefaultAsync();
            if (food == null)
            {
                return OperationResult<PlannerFood>.Invalid("This food is not available.");
            }

            var preferences = await GetPreferencesAsync(actor);
            var whyNot = preferences == null ? ChooseFirst : DietRules.WhyNot(food, preferences);
            return whyNot == null ? OperationResult<PlannerFood>.Success(food) : OperationResult<PlannerFood>.Invalid(preferences == null ? whyNot : food.Name + " cannot be used. " + whyNot);
        }

        private static IReadOnlyCollection<IFoodPortion> RestOfDay(MealPlan plan, int day, MealType meal) => plan.Items.Where(i => i.Day == day && i.Meal != meal).ToList();

        private static MealPlanItem NewItem(PlannedFood food, int day, MealItemSource source)
        {
            var item = new MealPlanItem { Day = day, Meal = food.Meal };
            Apply(item, food, source);
            return item;
        }

        private static void Apply(MealPlanItem item, PlannedFood planned, MealItemSource source)
        {
            var food = planned.Food;
            item.FoodId = food.Id;
            item.FoodName = food.Name;
            item.PreparationState = food.PreparationState;
            item.Grams = planned.Grams;
            item.CaloriesPer100g = food.CaloriesPer100g;
            item.ProteinPer100g = food.ProteinPer100g;
            item.CarbohydratePer100g = food.CarbohydratePer100g;
            item.FatPer100g = food.FatPer100g;
            item.Source = source;
        }

        private static decimal OneDecimal(decimal grams) => decimal.Round(grams, 1, MidpointRounding.AwayFromZero);

        private static IEnumerable<string> DateErrors(DateTime? startsOn)
        {
            if (startsOn.HasValue && (startsOn.Value.Date < TrackingRules.Today || startsOn.Value.Date > TrackingRules.Today.AddDays(MaxDaysAhead)))
            {
                yield return "The first day can be today or up to one year from now.";
            }
        }
    }
}
