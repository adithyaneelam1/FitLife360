using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Services.Reference;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Sources &amp; references. Admins and Food Editors list, view, add and edit;
    /// only Admins deactivate, reactivate and delete (delete only when the source is not cited).
    /// </summary>
    [FitLifeAuthorize(Roles = RoleNames.AdminOrFoodEditor)]
    public class SourcesController : AdminControllerBase
    {
        private readonly ISourceService _injected;

        public SourcesController()
        {
        }

        public SourcesController(ISourceService service)
        {
            _injected = service;
        }

        private ISourceService Sources => _injected ?? new SourceService(Db);

        // GET: /admin/sources?q=&type=&status=&page=
        public async Task<ActionResult> Index(string q, SourceType? type, ActiveFilter status = ActiveFilter.Active, int page = 1)
        {
            var results = await Sources.SearchAsync(new SourceListCriteria { Query = q, Type = type, Status = status, Page = page });
            ViewBag.Title = "Sources & references";
            return View(new SourcesIndexViewModel { Query = q, Type = type, Status = status, Results = results, IsAdmin = User.IsInRole(RoleNames.Admin) });
        }

        // GET: /admin/sources/details/5
        public async Task<ActionResult> Details(int id)
        {
            var details = await Sources.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = details.Source.ShortName;
            return View(new SourceDetailsViewModel { Details = details, IsAdmin = User.IsInRole(RoleNames.Admin) });
        }

        // GET: /admin/sources/create
        public ActionResult Create()
        {
            ViewBag.Title = "Add source";
            return View(new SourceFormViewModel());
        }

        // POST: /admin/sources/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(SourceFormViewModel model)
        {
            ViewBag.Title = "Add source";
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await Sources.CreateAsync(model.ToInput(), CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, SourceFormViewModel.ErrorFields);
                return View(model);
            }

            FlashSuccess("Source “" + model.ShortName.Trim() + "” was added.");
            return RedirectToAction("Details", new { id = result.Value });
        }

        // GET: /admin/sources/edit/5
        public async Task<ActionResult> Edit(int id)
        {
            var details = await Sources.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit " + details.Source.ShortName;
            return View(SourceFormViewModel.From(details.Source));
        }

        // POST: /admin/sources/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, SourceFormViewModel model)
        {
            model.Id = id;
            ViewBag.Title = "Edit source";
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await Sources.UpdateAsync(id, model.ToInput(), CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, SourceFormViewModel.ErrorFields);
                return View(model);
            }

            FlashSuccess("Source “" + model.ShortName.Trim() + "” was saved.");
            return RedirectToAction("Details", new { id });
        }

        // POST: /admin/sources/deactivate/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public Task<ActionResult> Deactivate(int id) => SetActive(id, false);

        // POST: /admin/sources/activate/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public Task<ActionResult> Activate(int id) => SetActive(id, true);

        // POST: /admin/sources/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Delete(int id)
        {
            var details = await Sources.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            var result = await Sources.DeleteAsync(id, CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                FlashError(string.Join(" ", result.Errors));
                return RedirectToAction("Details", new { id });
            }

            FlashSuccess("Source “" + details.Source.ShortName + "” was deleted.");
            return RedirectToAction("Index");
        }

        private async Task<ActionResult> SetActive(int id, bool active)
        {
            var result = await Sources.SetActiveAsync(id, active, CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                FlashError(string.Join(" ", result.Errors));
            }
            else
            {
                FlashSuccess(active ? "The source is active again." : "The source was deactivated. It stays on existing foods but can't be chosen for new entries.");
            }

            return RedirectToAction("Details", new { id });
        }
    }
}
