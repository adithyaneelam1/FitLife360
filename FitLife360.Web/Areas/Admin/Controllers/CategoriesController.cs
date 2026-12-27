using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Services.Reference;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Food categories. Admins and Food Editors list and view; only Admins create, edit, translate,
    /// deactivate, reactivate and delete. Slug and image folder are fixed after creation. A category
    /// in use can only be deactivated; permanent deletion is allowed only when no food uses it.
    /// </summary>
    [FitLifeAuthorize(Roles = RoleNames.AdminOrFoodEditor)]
    public class CategoriesController : AdminControllerBase
    {
        private readonly ICategoryService _injected;

        public CategoriesController()
        {
        }

        public CategoriesController(ICategoryService service)
        {
            _injected = service;
        }

        private ICategoryService Categories => _injected ?? new CategoryService(Db);

        // GET: /admin/categories?q=&status=&page=
        public async Task<ActionResult> Index(string q, ActiveFilter status = ActiveFilter.All, int page = 1)
        {
            var results = await Categories.SearchAsync(new CategoryListCriteria { Query = q, Status = status, Page = page });
            ViewBag.Title = "Food categories";
            return View(new CategoriesIndexViewModel
            {
                Query = q,
                Status = status,
                Results = results,
                IsAdmin = User.IsInRole(RoleNames.Admin)
            });
        }

        // GET: /admin/categories/create
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Create()
        {
            ViewBag.Title = "Add category";
            var all = await Categories.ListAsync(includeInactive: true);
            var next = 1;
            foreach (var c in all)
            {
                if (c.SortOrder >= next)
                {
                    next = c.SortOrder + 1;
                }
            }

            return View(new CategoryCreateViewModel { SortOrder = next });
        }

        // POST: /admin/categories/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Create(CategoryCreateViewModel model)
        {
            ViewBag.Title = "Add category";
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await Categories.CreateAsync(model.ToInput(), CurrentActor);
            if (!result.Succeeded)
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, CategoryCreateViewModel.ErrorFields);
                return View(model);
            }

            FlashSuccess("Category “" + model.Name.Trim() + "” was created. Add its Telugu and Hindi names below.");
            return RedirectToAction("Details", new { id = result.Value });
        }

        // GET: /admin/categories/details/5  (details + edit)
        public async Task<ActionResult> Details(int id)
        {
            var details = await Categories.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            return DetailsView(details, new CategoryEditViewModel
            {
                Id = id,
                Name = details.Category.Name,
                Description = details.Category.Description,
                SortOrder = details.Category.SortOrder
            });
        }

        // POST: /admin/categories/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Edit(int id, CategoryEditViewModel model)
        {
            model.Id = id;
            var details = await Categories.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var result = await Categories.UpdateAsync(id, model.ToInput(), CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Category details were saved.");
                    return RedirectToAction("Details", new { id });
                }

                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                AddErrors(result, CategoryEditViewModel.ErrorFields);
            }

            return DetailsView(details, model);
        }

        // POST: /admin/categories/savetranslation/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> SaveTranslation(int id, int languageId, string name)
        {
            // Translations are optional: an empty box is never an error.
            if (string.IsNullOrWhiteSpace(name))
            {
                var details = await Categories.GetDetailsAsync(id);
                if (details == null)
                {
                    return HttpNotFound();
                }

                var translation = details.Translations.FirstOrDefault(t => t.LanguageId == languageId);
                if (translation != null && !translation.IsMissing)
                {
                    var removed = await Categories.RemoveTranslationAsync(id, languageId, CurrentActor);
                    return AfterChange(id, removed, translation.LanguageName + " name removed. Translations are optional.");
                }

                FlashInfo("No " + (translation?.LanguageName ?? "translated") + " name was entered. Translations are optional, so nothing was changed.");
                return RedirectToAction("Details", new { id });
            }

            var result = await Categories.SetTranslationAsync(id, languageId, name, CurrentActor);
            return AfterChange(id, result, "Translation saved.");
        }

        // POST: /admin/categories/removetranslation/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> RemoveTranslation(int id, int languageId)
        {
            var result = await Categories.RemoveTranslationAsync(id, languageId, CurrentActor);
            return AfterChange(id, result, "Translation removed.");
        }

        // POST: /admin/categories/deactivate/5  (confirmed in a dialog)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Deactivate(int id)
        {
            var result = await Categories.SetActiveAsync(id, false, CurrentActor);
            return AfterChange(id, result, "The category was deactivated. Its foods are hidden from public pages until it is reactivated.");
        }

        // POST: /admin/categories/activate/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Activate(int id)
        {
            var result = await Categories.SetActiveAsync(id, true, CurrentActor);
            return AfterChange(id, result, "The category is active again.");
        }

        // POST: /admin/categories/delete/5  (confirmed in a dialog; only when unused)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [FitLifeAuthorize(Roles = RoleNames.Admin)]
        public async Task<ActionResult> Delete(int id)
        {
            var details = await Categories.GetDetailsAsync(id);
            if (details == null)
            {
                return HttpNotFound();
            }

            var result = await Categories.DeleteAsync(id, CurrentActor);
            if (!result.Succeeded)
            {
                return AfterChange(id, result, null);
            }

            FlashSuccess("Category “" + details.Category.Name + "” was deleted permanently.");
            return RedirectToAction("Index");
        }

        private ActionResult DetailsView(CategoryDetails details, CategoryEditViewModel form)
        {
            ViewBag.Title = details.Category.Name;
            return View("Details", new CategoryDetailsViewModel
            {
                Details = details,
                Form = form,
                IsAdmin = User.IsInRole(RoleNames.Admin)
            });
        }

        private ActionResult AfterChange(int id, Core.Common.OperationResult result, string successMessage)
        {
            if (result.Succeeded)
            {
                FlashSuccess(successMessage);
            }
            else
            {
                var failure = ResultForFailure(result);
                if (failure != null)
                {
                    return failure;
                }

                FlashError(string.Join(" ", result.Errors));
            }

            return RedirectToAction("Details", new { id });
        }
    }
}
