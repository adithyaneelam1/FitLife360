using System;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Common.Constants;
using FitLife360.Core.Interfaces;
using FitLife360.Data;
using FitLife360.Services.Admin;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;
using Microsoft.AspNet.Identity.Owin;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class DashboardController : Controller
    {
        private readonly IAdminDashboardService _dashboardService;

        public DashboardController()
        {
        }

        public DashboardController(IAdminDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        private IAdminDashboardService DashboardService =>
            _dashboardService ?? new AdminDashboardService(HttpContext.GetOwinContext().Get<FitLife360DbContext>());

        // GET: /admin  (optional ?range=7|30|90)
        public async Task<ActionResult> Index(int? range)
        {
            var days = DashboardCalculations.NormalizeRange(range);
            var utcNow = DateTime.UtcNow;

            var summary = await DashboardService.GetSummaryAsync(utcNow);
            var series = await DashboardService.GetDailySignupsAsync(days, utcNow);

            ViewBag.Title = "Dashboard";
            return View(new DashboardViewModel(summary, series, days));
        }
    }
}
