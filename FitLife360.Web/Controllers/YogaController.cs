using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Wellness;
using FitLife360.Services.Wellness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Public yoga classes and instructors.</summary>
    public class YogaController : AppControllerBase
    {
        private YogaClassService Classes => new YogaClassService(Db);

        // GET: /yoga?query=&instructor=&style=&difficulty=&online=&page=
        public async Task<ActionResult> Index(YogaClassCriteria criteria)
        {
            ViewBag.Title = "Yoga classes";
            return View(new YogaIndexViewModel { Criteria = criteria, Results = await Classes.SearchPublicAsync(criteria) });
        }

        // GET: /yoga/details/morning-hatha-2027-01-10
        public async Task<ActionResult> Details(string id)
        {
            var details = await Classes.GetPublicAsync(id, CurrentActor);
            if (details == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = details.Class.Title;
            return View(details);
        }

        // GET: /yoga/instructors?q=&page=
        public async Task<ActionResult> Instructors(string q, int page = 1)
        {
            ViewBag.Title = "Yoga instructors";
            return View(new InstructorsViewModel { Query = q, Results = await Classes.ListInstructorsAsync(q, page) });
        }
    }
}
