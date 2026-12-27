using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Tracking;
using FitLife360.Services.Tracking;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>A person's own weight history and the BMI worked out from it.</summary>
    public class WeightController : TrackingControllerBase
    {
        private WeightService Weights => new WeightService(Db);

        private TrackingProfileService Profiles => new TrackingProfileService(Db);

        // GET: /weight?page=
        public Task<ActionResult> Index(int page = 1) => IndexView(new WeightInput { LoggedOn = TrackingRules.Today }, page);

        // POST: /weight/add
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Add([Bind(Prefix = "Input")] WeightInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Weights.AddAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your weight was saved.");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await IndexView(input, 1);
        }

        // GET: /weight/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /weight/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] WeightInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Weights.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your weight was changed.");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /weight/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            return Finish(await Weights.DeleteAsync(id, rowVersion, CurrentActor), "The weight was deleted.", RedirectToAction("Index"));
        }

        // GET: /weight/bmi?page=
        public Task<ActionResult> Bmi(int page = 1) => BmiView(null, page);

        // POST: /weight/height
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Height([Bind(Prefix = "Input")] HeightInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Profiles.SaveHeightAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your height was saved.");
                    return RedirectToAction("Bmi");
                }

                AddErrors(result);
            }

            return await BmiView(input, 1);
        }

        private async Task<ActionResult> IndexView(WeightInput input, int page)
        {
            ViewBag.Title = "Weight";
            return View("Index", new WeightIndexViewModel
            {
                Input = input,
                Profile = await Profiles.GetAsync(CurrentActor),
                Results = await Weights.ListAsync(CurrentActor, page),
                Recent = await Weights.GetRecentAsync(CurrentActor)
            });
        }

        private async Task<ActionResult> EditView(int id, WeightInput input)
        {
            var entry = await Weights.GetAsync(id, CurrentActor);
            if (entry == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit weight";
            return View("Edit", new WeightEditViewModel
            {
                Entry = entry,
                Input = input ?? new WeightInput { LoggedOn = entry.LoggedOn, WeightKg = entry.WeightKg, RowVersion = Convert.ToBase64String(entry.RowVersion) }
            });
        }

        private async Task<ActionResult> BmiView(HeightInput input, int page)
        {
            ViewBag.Title = "BMI";
            var profile = await Profiles.GetAsync(CurrentActor);
            return View("Bmi", new BmiViewModel
            {
                Input = input ?? new HeightInput { HeightCm = profile.HeightCm, RowVersion = profile.RowVersion == null ? null : Convert.ToBase64String(profile.RowVersion) },
                Profile = profile,
                Results = await Weights.ListAsync(CurrentActor, page),
                Recent = await Weights.GetRecentAsync(CurrentActor)
            });
        }
    }
}
