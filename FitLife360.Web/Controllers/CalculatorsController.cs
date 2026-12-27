using System.Web.Mvc;
using FitLife360.Services.Wellness;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Public health calculators. Posted (never in the URL) because the inputs are personal; nothing is stored.</summary>
    public class CalculatorsController : Controller
    {
        // GET: /calculators
        public ActionResult Index()
        {
            return View(new HealthCalculatorViewModel());
        }

        // POST: /calculators
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Index(HealthCalculatorViewModel model)
        {
            model.Result = ModelState.IsValid
                ? HealthCalculations.Estimate(model.Sex.Value, model.Age.Value, model.HeightCm.Value, model.WeightKg.Value, model.Activity.Value)
                : null;
            return View(model);
        }
    }
}
