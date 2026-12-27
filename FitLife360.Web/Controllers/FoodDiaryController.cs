using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Tracking;
using FitLife360.Services.Foods;
using FitLife360.Services.Tracking;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>What a person ate, using the verified foods of the encyclopedia.</summary>
    public class FoodDiaryController : TrackingControllerBase
    {
        private FoodDiaryService Diary => new FoodDiaryService(Db);

        // GET: /fooddiary?date=2027-01-10
        public async Task<ActionResult> Index(DateTime? date)
        {
            ViewBag.Title = "Food diary";
            return View(await Diary.GetDayAsync(Day(date), CurrentActor));
        }

        // GET: /fooddiary/add?date=&meal=&query=&page=
        public async Task<ActionResult> Add(DateTime? date, string query, MealType meal = MealType.Breakfast, int page = 1)
        {
            ViewBag.Title = "Add food";
            return View(new FoodAddViewModel
            {
                Date = Day(date),
                Meal = meal,
                Results = await new FoodSearchService(Db).SearchAsync(new FoodSearchCriteria { Query = query, Page = page, PageSize = 12 })
            });
        }

        // GET: /fooddiary/create?foodId=5&date=&meal=
        public Task<ActionResult> Create(int foodId, DateTime? date, MealType meal = MealType.Breakfast)
        {
            return CreateView(new FoodLogInput { FoodId = foodId, LoggedOn = Day(date), Meal = meal, Grams = 100 });
        }

        // POST: /fooddiary/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] FoodLogInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Diary.AddAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The food was added.");
                    return RedirectToAction("Index", new { date = Iso(input.LoggedOn) });
                }

                AddErrors(result);
            }

            return await CreateView(input);
        }

        // GET: /fooddiary/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /fooddiary/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] FoodLogInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Diary.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The entry was changed.");
                    return RedirectToAction("Index", new { date = Iso(input.LoggedOn) });
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /fooddiary/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion, DateTime? date)
        {
            return Finish(await Diary.DeleteAsync(id, rowVersion, CurrentActor), "The entry was deleted.", RedirectToAction("Index", new { date = Iso(Day(date)) }));
        }

        private async Task<ActionResult> CreateView(FoodLogInput input)
        {
            var food = await Diary.GetFoodAsync(input?.FoodId ?? 0);
            if (food == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Add " + food.Name;
            return View("Entry", new FoodEntryViewModel { Food = food, Input = input });
        }

        private async Task<ActionResult> EditView(int id, FoodLogInput input)
        {
            var entry = await Diary.GetAsync(id, CurrentActor);
            if (entry == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit " + entry.FoodName;
            return View("Entry", new FoodEntryViewModel
            {
                Entry = entry,
                Food = new TrackableFood
                {
                    Id = entry.FoodId,
                    Name = entry.FoodName,
                    CaloriesPer100g = entry.CaloriesPer100g,
                    ProteinPer100g = entry.ProteinPer100g,
                    CarbohydratePer100g = entry.CarbohydratePer100g,
                    FatPer100g = entry.FatPer100g
                },
                Input = input ?? new FoodLogInput { FoodId = entry.FoodId, LoggedOn = entry.LoggedOn, Meal = entry.Meal, Grams = entry.Grams, RowVersion = Convert.ToBase64String(entry.RowVersion) }
            });
        }
    }
}
