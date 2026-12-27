using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Enums;
using FitLife360.Services.Diet;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>A person's diet choices and meal plans.</summary>
    [MissingTableError("~/Views/DietPlanner/NotReady.cshtml")]
    public class DietPlannerController : TrackingControllerBase
    {
        private MealPlanService Plans => new MealPlanService(Db);

        // GET: /dietplanner?page=
        public async Task<ActionResult> Index(int page = 1)
        {
            ViewBag.Title = "Diet Planner";
            return View(await Plans.ListAsync(CurrentActor, page));
        }

        // GET: /dietplanner/preferences
        public async Task<ActionResult> Preferences()
        {
            var saved = await Plans.GetPreferencesAsync(CurrentActor);
            return await PreferencesView(saved, saved == null ? new DietPreferencesInput() : ToInput(saved));
        }

        // POST: /dietplanner/preferences
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Preferences([Bind(Prefix = "Input")] DietPreferencesInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Plans.SavePreferencesAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your choices were saved.");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await PreferencesView(await Plans.GetPreferencesAsync(CurrentActor), input ?? new DietPreferencesInput());
        }

        // GET: /dietplanner/create
        public async Task<ActionResult> Create() => await CreateView(await Plans.NewPlanAsync(CurrentActor));

        // POST: /dietplanner/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] MealPlanInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Plans.CreateAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your plan is ready. You can replace any food or meal.");
                    return RedirectToAction("Details", new { id = result.Value });
                }

                AddErrors(result);
            }

            return await CreateView(input ?? new MealPlanInput());
        }

        // GET: /dietplanner/details/5?day=
        public async Task<ActionResult> Details(int id, int day = 0)
        {
            var view = await Plans.GetAsync(id, CurrentActor);
            if (!HasDay(view, day))
            {
                return HttpNotFound();
            }

            ViewBag.Title = view.Plan.Name;
            return View(new MealPlanDayViewModel { View = view, Day = day });
        }

        // GET: /dietplanner/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /dietplanner/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] MealPlanDetailsInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Plans.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The plan was changed.");
                    return RedirectToAction("Details", new { id });
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /dietplanner/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            return Finish(await Plans.DeleteAsync(id, rowVersion, CurrentActor), "The plan was deleted.", RedirectToAction("Index"));
        }

        // GET: /dietplanner/addfood/5?day=&meal=
        public async Task<ActionResult> AddFood(int id, int day, MealType meal)
        {
            var view = await Plans.GetAsync(id, CurrentActor);
            if (!HasDay(view, day) || !DietRules.Meals.Contains(meal))
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Add food to " + DietRules.NameOf(meal).ToLowerInvariant();
            return View(new PlanMealViewModel
            {
                View = view,
                Day = day,
                Meal = meal,
                Choice = await Plans.GetChoiceAsync(view.Preferences),
                Input = new PlanFoodInput { Day = day, Meal = meal, Grams = 100, RowVersion = Version(view.Plan) }
            });
        }

        // POST: /dietplanner/addfood/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> AddFood(int id, [Bind(Prefix = "Input")] PlanFoodInput input)
        {
            input = input ?? new PlanFoodInput();
            var result = await Plans.AddFoodAsync(id, input, CurrentActor);
            return Finish(result, "The food was added.", RedirectToAction(result.Succeeded ? "Details" : "AddFood", new { id, day = input.Day, meal = result.Succeeded ? (MealType?)null : input.Meal }));
        }

        // GET: /dietplanner/food/5?itemId=
        public async Task<ActionResult> Food(int id, int itemId)
        {
            var view = await Plans.GetAsync(id, CurrentActor);
            var item = view?.Plan.Items.SingleOrDefault(i => i.Id == itemId);
            if (item == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = item.FoodName;
            return View(new PlanItemViewModel
            {
                View = view,
                Day = item.Day,
                Item = item,
                Alternatives = await Plans.GetAlternativesAsync(view, item),
                Input = new PlanFoodInput { Day = item.Day, Meal = item.Meal, FoodId = item.FoodId, Grams = item.Grams, RowVersion = Version(view.Plan) }
            });
        }

        // POST: /dietplanner/food/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Food(int id, int itemId, [Bind(Prefix = "Input")] PlanFoodInput input)
        {
            input = input ?? new PlanFoodInput();
            var result = await Plans.ChangeFoodAsync(id, itemId, input, CurrentActor);
            return Finish(result, "The plan was changed.", result.Succeeded ? ToDay(id, input.Day) : RedirectToAction("Food", new { id, itemId }));
        }

        // POST: /dietplanner/removefood/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveFood(int id, int itemId, int day, string rowVersion)
        {
            return Finish(await Plans.RemoveFoodAsync(id, itemId, rowVersion, CurrentActor), "The food was removed.", ToDay(id, day));
        }

        /// <summary>"Leave this food out from now on". The plan itself stays as it is.</summary>
        // POST: /dietplanner/leaveout/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> LeaveOut(int id, int itemId, int foodId)
        {
            var saved = await Plans.GetPreferencesAsync(CurrentActor);
            if (saved == null)
            {
                FlashError(MealPlanService.ChooseFirst);
                return RedirectToAction("Preferences");
            }

            var input = ToInput(saved);
            input.NewLeftOutFoodId = foodId;
            return Finish(await Plans.SavePreferencesAsync(input, CurrentActor), "New suggestions leave this food out. Replace it here if you do not want it in this plan.", RedirectToAction("Food", new { id, itemId }));
        }

        // GET: /dietplanner/replacemeal/5?day=&meal=&seed=
        public async Task<ActionResult> ReplaceMeal(int id, int day, MealType meal, int seed = 1)
        {
            var view = await Plans.GetAsync(id, CurrentActor);
            if (!HasDay(view, day) || !DietRules.Meals.Contains(meal))
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Replace " + DietRules.NameOf(meal).ToLowerInvariant();
            ViewBag.NextSeed = seed % 1000 + 1;
            return View(new PlanMealViewModel
            {
                View = view,
                Day = day,
                Meal = meal,
                Options = (await Plans.SuggestMealsAsync(view, day, meal, 3, seed)).Select(foods => new MealOptionViewModel { Plan = view.Plan, Day = day, Meal = meal, Foods = foods }).ToList()
            });
        }

        // POST: /dietplanner/replacemeal/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ReplaceMeal(int id, PlanMealInput input, int[] foodIds, bool isAi = false)
        {
            var result = await Plans.ReplaceMealAsync(id, input, foodIds, isAi ? MealItemSource.Ai : MealItemSource.Planner, CurrentActor);
            return Finish(result, "The meal was replaced.", ToDay(id, input.Day));
        }

        // GET: /dietplanner/shopping/5
        public async Task<ActionResult> Shopping(int id)
        {
            ViewBag.Title = "Shopping list";
            var list = await Plans.GetShoppingListAsync(id, CurrentActor);
            return list == null ? HttpNotFound() : (ActionResult)View(list);
        }

        // GET: /dietplanner/compare/5
        public async Task<ActionResult> Compare(int id)
        {
            ViewBag.Title = "Plan and food diary";
            var comparison = await Plans.CompareWithDiaryAsync(id, CurrentActor);
            return comparison == null ? HttpNotFound() : (ActionResult)View(comparison);
        }

        private static bool HasDay(MealPlanView view, int day) => view != null && day >= 0 && day < view.Plan.Days;

        private static string Version(MealPlan plan) => Convert.ToBase64String(plan.RowVersion);

        private ActionResult ToDay(int id, int day) => RedirectToAction("Details", new { id, day });

        private static DietPreferencesInput ToInput(DietPreferences saved)
        {
            return new DietPreferencesInput
            {
                Diet = saved.Diet,
                Allergens = DietRules.Split(saved.Allergens).ToList(),
                LeftOutFoodIds = saved.LeftOutFoods.Select(f => f.FoodId).ToList(),
                RowVersion = Convert.ToBase64String(saved.RowVersion)
            };
        }

        private async Task<ActionResult> PreferencesView(DietPreferences saved, DietPreferencesInput input)
        {
            ViewBag.Title = "Your food choices";
            var ids = saved?.LeftOutFoods.Select(f => f.FoodId).ToList() ?? new List<int>();
            return View("Preferences", new DietPreferencesViewModel
            {
                Input = input,
                Foods = await Plans.ListPublicFoodsAsync(),
                LeftOut = await Db.Foods.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Name)
            });
        }

        private async Task<ActionResult> CreateView(MealPlanInput input)
        {
            var preferences = await Plans.GetPreferencesAsync(CurrentActor);
            if (preferences == null)
            {
                return RedirectToAction("Preferences");
            }

            ViewBag.Title = "New meal plan";
            return View("Create", new MealPlanFormViewModel { Input = input, Preferences = preferences, Choice = await Plans.GetChoiceAsync(preferences) });
        }

        private async Task<ActionResult> EditView(int id, MealPlanDetailsInput input)
        {
            var view = await Plans.GetAsync(id, CurrentActor);
            if (view == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit " + view.Plan.Name;
            return View("Edit", new MealPlanEditViewModel
            {
                Plan = view.Plan,
                Input = input ?? new MealPlanDetailsInput { Name = view.Plan.Name, StartsOn = view.Plan.StartsOn, RowVersion = Version(view.Plan) }
            });
        }
    }
}
