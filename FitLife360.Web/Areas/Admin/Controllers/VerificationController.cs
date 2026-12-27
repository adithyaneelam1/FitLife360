using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Interfaces;
using FitLife360.Services.Nutrition;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// The verification queue (Step 5): nutrition profiles waiting for a second-person review.
    /// Admin only — the two-person rule is enforced in NutritionProfileService/VerificationRules.
    /// </summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    public class VerificationController : AdminControllerBase
    {
        private INutritionProfileService Profiles => new NutritionProfileService(Db);

        // GET: /admin/verification
        public async Task<ActionResult> Index()
        {
            var items = await Profiles.GetVerificationQueueAsync(CurrentActor);
            ViewBag.Title = "Verification queue";
            return View(new VerificationQueueViewModel { Items = items });
        }

        // GET: /admin/verification/review/5?profileId=9
        public async Task<ActionResult> Review(int id, int profileId)
        {
            var profile = await Profiles.GetForEditAsync(profileId);
            if (profile == null || profile.FoodId != id)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Review nutrition profile";
            var history = await Profiles.GetHistoryAsync(profileId);
            return View(new NutritionReviewViewModel
            {
                Profile = profile,
                History = history
            });
        }
    }
}
