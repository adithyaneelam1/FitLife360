using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Tracking;
using FitLife360.Services.Tracking;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>The personal dashboard, goals and reports.</summary>
    public class TrackingController : TrackingControllerBase
    {
        private const string Month = "month";

        private TrackingReportService Reporting => new TrackingReportService(Db);

        private TrackingProfileService Profiles => new TrackingProfileService(Db);

        // GET: /tracking?period=week|month
        public async Task<ActionResult> Index(string period)
        {
            ViewBag.Title = "Personal tracking";
            var isMonth = period == Month;
            return View(new TrackingDashboardViewModel { IsMonth = isMonth, Data = await Reporting.GetDashboardAsync(isMonth ? 30 : 7, CurrentActor) });
        }

        // GET: /tracking/reports?period=week|month&date=2027-01-10
        public async Task<ActionResult> Reports(string period, DateTime? date)
        {
            ViewBag.Title = "Reports";
            var isMonth = period == Month;
            var day = Day(date);
            var from = isMonth ? TrackingRules.MonthStart(day) : TrackingRules.Monday(day);
            var next = isMonth ? from.AddMonths(1) : from.AddDays(7);
            return View(new TrackingReportViewModel
            {
                IsMonth = isMonth,
                Report = await Reporting.GetAsync(from, next.AddDays(-1), CurrentActor),
                Previous = isMonth ? from.AddMonths(-1) : from.AddDays(-7),
                Next = next > TrackingRules.Today ? (DateTime?)null : next
            });
        }

        // GET: /tracking/goals
        public Task<ActionResult> Goals() => GoalsView(null);

        // POST: /tracking/goals
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Goals([Bind(Prefix = "Input")] GoalsInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Profiles.SaveGoalsAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your goals were saved.");
                    return RedirectToAction("Goals");
                }

                AddErrors(result);
            }

            return await GoalsView(input);
        }

        private async Task<ActionResult> GoalsView(GoalsInput input)
        {
            ViewBag.Title = "My goals";
            var profile = await Profiles.GetAsync(CurrentActor);
            return View("Goals", new GoalsViewModel
            {
                Profile = profile,
                Input = input ?? new GoalsInput
                {
                    TargetWeightKg = profile.TargetWeightKg,
                    DailyCalories = profile.DailyCalories,
                    DailyProteinGrams = profile.DailyProteinGrams,
                    DailyWaterMl = profile.DailyWaterMl,
                    WeeklyWorkoutDays = profile.WeeklyWorkoutDays,
                    WeeklyWorkoutMinutes = profile.WeeklyWorkoutMinutes,
                    RowVersion = profile.RowVersion == null ? null : Convert.ToBase64String(profile.RowVersion)
                }
            });
        }
    }
}
