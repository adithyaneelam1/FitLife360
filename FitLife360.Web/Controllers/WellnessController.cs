using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Enums;
using FitLife360.Core.Wellness;
using FitLife360.Services.Wellness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Published articles, guided meditations and breathing exercises.</summary>
    public class WellnessController : AppControllerBase
    {
        // GET: /wellness?query=&type=&page=
        public async Task<ActionResult> Index(WellnessCriteria criteria)
        {
            ViewBag.Title = criteria.Type == WellnessContentType.Meditation ? "Guided meditations"
                : criteria.Type == WellnessContentType.Breathing ? "Breathing exercises"
                : criteria.Type == WellnessContentType.Article ? "Wellness articles" : "Wellness library";
            return View(new WellnessIndexViewModel { Criteria = criteria, Results = await new WellnessContentService(Db).SearchAsync(criteria) });
        }

        // GET: /wellness/details/box-breathing
        public async Task<ActionResult> Details(string id)
        {
            var content = await new WellnessContentService(Db).GetPublicAsync(id);
            if (content == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = content.Title;
            return View(content);
        }
    }
}
