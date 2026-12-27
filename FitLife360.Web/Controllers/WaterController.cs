using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Tracking;
using FitLife360.Services.Tracking;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    public class WaterController : TrackingControllerBase
    {
        private WaterService Water => new WaterService(Db);

        // GET: /water?date=2027-01-10
        public Task<ActionResult> Index(DateTime? date) => IndexView(new WaterInput { LoggedOn = Day(date) });

        // POST: /water/add
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Add([Bind(Prefix = "Input")] WaterInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Water.AddAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess(input.AmountMl + " ml was added.");
                    return RedirectToAction("Index", new { date = Iso(input.LoggedOn) });
                }

                AddErrors(result);
            }

            return await IndexView(input);
        }

        // POST: /water/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion, DateTime? date)
        {
            return Finish(await Water.DeleteAsync(id, rowVersion, CurrentActor), "The entry was deleted.", RedirectToAction("Index", new { date = Iso(Day(date)) }));
        }

        private async Task<ActionResult> IndexView(WaterInput input)
        {
            ViewBag.Title = "Water";
            return View("Index", new WaterViewModel { Day = await Water.GetDayAsync(Day(input?.LoggedOn), CurrentActor), Input = input ?? new WaterInput() });
        }
    }
}
