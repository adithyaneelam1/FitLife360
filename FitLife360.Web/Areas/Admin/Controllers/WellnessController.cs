using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Enums;
using FitLife360.Core.Wellness;
using FitLife360.Services.Wellness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Wellness content management (Admins only).</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    public class WellnessController : AdminControllerBase
    {
        private WellnessContentService Items => new WellnessContentService(Db);

        // GET: /admin/wellness
        public async Task<ActionResult> Index(WellnessCriteria criteria)
        {
            ViewBag.Title = "Wellness content";
            return View(new WellnessIndexViewModel { Criteria = criteria, Results = await Items.SearchAsync(criteria, publishedOnly: false) });
        }

        // GET: /admin/wellness/create?type=Breathing
        public ActionResult Create(WellnessContentType type = WellnessContentType.Article) => CreateView(new WellnessContentInput { Type = type });

        // POST: /admin/wellness/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] WellnessContentInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Items.CreateAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The item was saved as a draft. Publish it to show it on the website.");
                    return RedirectToAction("Edit", new { id = result.Value });
                }

                AddErrors(result);
            }

            return CreateView(input);
        }

        // GET: /admin/wellness/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /admin/wellness/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] WellnessContentInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Items.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The item was saved.");
                    return RedirectToAction("Edit", new { id });
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /admin/wellness/setpublished/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SetPublished(int id, bool published, string rowVersion)
        {
            var result = await Items.SetPublishedAsync(id, published, rowVersion, CurrentActor);
            return Finish(result, published ? "The item is published." : "The item is a draft again.", RedirectToAction("Edit", new { id }));
        }

        // POST: /admin/wellness/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            var result = await Items.DeleteAsync(id, rowVersion, CurrentActor);
            return Finish(result, "The item was deleted.", result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Edit", new { id }));
        }

        private ActionResult CreateView(WellnessContentInput input)
        {
            ViewBag.Title = "Add " + EnumTitle(input?.Type);
            return View("Edit", new WellnessFormViewModel { Input = input ?? new WellnessContentInput() });
        }

        private static string EnumTitle(WellnessContentType? type)
        {
            return type == null ? "item" : Core.Fitness.EnumText.Of(type.Value).ToLowerInvariant();
        }

        private async Task<ActionResult> EditView(int id, WellnessContentInput input)
        {
            var c = await Items.GetAsync(id);
            if (c == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = c.Title;
            input = input ?? new WellnessContentInput
            {
                Title = c.Title,
                Summary = c.Summary,
                Body = c.Body,
                SafetyNotes = c.SafetyNotes,
                Sources = c.Sources,
                MediaUrl = c.MediaUrl,
                DurationMinutes = c.DurationMinutes,
                InhaleSeconds = c.InhaleSeconds,
                HoldSeconds = c.HoldSeconds,
                ExhaleSeconds = c.ExhaleSeconds,
                HoldAfterExhaleSeconds = c.HoldAfterExhaleSeconds,
                Rounds = c.Rounds,
                RowVersion = Convert.ToBase64String(c.RowVersion)
            };
            input.Type = c.Type;
            return View("Edit", new WellnessFormViewModel { Content = c, Input = input });
        }
    }
}
