using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Services.Wellness;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Controllers
{
    /// <summary>A member's own yoga class bookings.</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class YogaBookingsController : AppControllerBase
    {
        private YogaClassService Classes => new YogaClassService(Db);

        // GET: /yogabookings
        public async Task<ActionResult> Index()
        {
            ViewBag.Title = "My yoga bookings";
            return View(await Classes.GetMyBookingsAsync(CurrentActor));
        }

        // POST: /yogabookings/book/5 (class id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Book(int id, string slug, string rowVersion)
        {
            var result = await Classes.BookAsync(id, rowVersion, CurrentActor);
            return Finish(result, "Your place is booked.", result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Details", "Yoga", new { id = slug }));
        }

        // POST: /yogabookings/cancel/5 (booking id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Cancel(int id, string rowVersion)
        {
            return Finish(await Classes.CancelBookingAsync(id, rowVersion, CurrentActor), "Your booking was cancelled.", RedirectToAction("Index"));
        }
    }
}
