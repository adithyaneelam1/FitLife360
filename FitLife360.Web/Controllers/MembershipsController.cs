using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Services.Fitness;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Controllers
{
    /// <summary>A member's own gym memberships and requests.</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class MembershipsController : AppControllerBase
    {
        private GymMembershipService Memberships => new GymMembershipService(Db);

        // GET: /memberships
        public async Task<ActionResult> Index()
        {
            ViewBag.Title = "My memberships";
            return View(await Memberships.GetMineAsync(CurrentActor));
        }

        // POST: /memberships/request/5 (plan id)
        [HttpPost]
        [ActionName("Request")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RequestMembership(int id, string gym, string rowVersion)
        {
            var result = await Memberships.RequestAsync(id, rowVersion, CurrentActor);
            return Finish(result, "Your request was sent. The gym will answer it here.",
                result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Details", "Gyms", new { id = gym }));
        }

        // POST: /memberships/withdraw/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Withdraw(int id, string rowVersion)
        {
            return Finish(await Memberships.WithdrawAsync(id, rowVersion, CurrentActor), "Your request was withdrawn.", RedirectToAction("Index"));
        }
    }
}
