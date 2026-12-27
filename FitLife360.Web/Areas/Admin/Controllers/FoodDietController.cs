using System;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Diet;
using FitLife360.Services.Diet;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Admins confirm the origin and allergens of foods for the Diet Planner.</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    [MissingTableError("~/Views/DietPlanner/NotReady.cshtml")]
    public class FoodDietController : AdminControllerBase
    {
        private FoodDietService FoodDiet => new FoodDietService(Db);

        // GET: /admin/fooddiet?q=&open=&page=
        public async Task<ActionResult> Index(string q, bool open = false, int page = 1)
        {
            ViewBag.Title = "Diet & allergens";
            return View(new FoodDietIndexViewModel { Query = q, OnlyNotConfirmed = open, Results = await FoodDiet.ListAsync(q, open, page) });
        }

        // GET: /admin/fooddiet/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /admin/fooddiet/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] FoodDietInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await FoodDiet.ConfirmAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The diet and allergen information was confirmed.");
                    return RedirectToAction("Index");
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        private async Task<ActionResult> EditView(int id, FoodDietInput input)
        {
            var name = await FoodDiet.GetFoodNameAsync(id);
            if (name == null)
            {
                return HttpNotFound();
            }

            var info = await FoodDiet.GetAsync(id);
            ViewBag.Title = name;
            return View("Edit", new FoodDietEditViewModel
            {
                FoodId = id,
                FoodName = name,
                Info = info,
                Input = input ?? (info == null ? new FoodDietInput() : new FoodDietInput { Origin = info.Origin, Allergens = DietRules.Split(info.Allergens).ToList(), Basis = info.Basis, RowVersion = Convert.ToBase64String(info.RowVersion) })
            });
        }
    }
}
