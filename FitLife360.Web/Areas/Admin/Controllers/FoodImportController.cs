using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Services.Imports;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Admin only: previews the reviewed starter dataset and, on confirmation, imports it as drafts.</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    public class FoodImportController : AdminControllerBase
    {
        // GET: /admin/foodimport
        public async Task<ActionResult> Index()
        {
            var dataset = FoodImportDataset.LoadEmbedded();
            ViewBag.Title = "Import starter foods";
            if (dataset == null)
            {
                return View("NoData");
            }

            return View(new FoodImportViewModel
            {
                DatasetName = dataset.Name,
                DatasetVersion = dataset.Version,
                Report = await new FoodImportService(Db).PreviewAsync(dataset)
            });
        }

        // POST: /admin/foodimport/import
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Import()
        {
            var dataset = FoodImportDataset.LoadEmbedded();
            if (dataset == null)
            {
                return RedirectToAction("Index");
            }

            var result = await new FoodImportService(Db).ImportAsync(dataset, CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                FlashError(string.Join(" ", result.Errors));
                return RedirectToAction("Index");
            }

            var message = DisplayNames.Plural(result.Value.Imported.Count, "food was", "foods were") + " imported as drafts.";
            if (result.Value.Skipped.Count > 0)
            {
                message += " Skipped: " + string.Join(", ", result.Value.Skipped) + ".";
            }

            FlashSuccess(message);
            return RedirectToAction("Index", "Foods");
        }
    }
}
