using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Core.Enums;
using FitLife360.Core.Wellness;
using FitLife360.Services.Wellness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Yoga class management for approved trainers (their own classes) and Admins (all classes).</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class YogaClassesController : AppControllerBase
    {
        private YogaClassService Classes => new YogaClassService(Db);

        // GET: /yogaclasses
        public async Task<ActionResult> Index(int page = 1)
        {
            ViewBag.Title = "Manage yoga classes";
            return View(new ManagedClassesViewModel { CanCreate = await Classes.CanCreateAsync(CurrentActor), Results = await Classes.ListManageableAsync(CurrentActor, page) });
        }

        // GET: /yogaclasses/create
        public async Task<ActionResult> Create()
        {
            return await Classes.CanCreateAsync(CurrentActor) ? CreateView(new YogaClassInput { DurationMinutes = 60, Capacity = 15 }) : Forbidden();
        }

        // POST: /yogaclasses/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] YogaClassInput input)
        {
            if (!await Classes.CanCreateAsync(CurrentActor))
            {
                return Forbidden();
            }

            if (ModelState.IsValid)
            {
                var result = await Classes.CreateAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The class was saved as a draft. Publish it to open bookings.");
                    return RedirectToAction("Edit", new { id = result.Value });
                }

                AddErrors(result);
            }

            return CreateView(input);
        }

        // GET: /yogaclasses/edit/5
        public Task<ActionResult> Edit(int id) => EditorView(id, null);

        // POST: /yogaclasses/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] YogaClassInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Classes.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The class was saved.");
                    return RedirectToAction("Edit", new { id });
                }

                AddErrors(result);
            }

            return await EditorView(id, input);
        }

        // POST: /yogaclasses/setpublished/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SetPublished(int id, bool published, string rowVersion)
        {
            var result = await Classes.SetPublishedAsync(id, published, rowVersion, CurrentActor);
            return Finish(result, published ? "The class is public and can be booked." : "The class is a draft again.", RedirectToAction("Edit", new { id }));
        }

        // POST: /yogaclasses/cancel/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Cancel(int id, string reason, string rowVersion)
        {
            return Finish(await Classes.CancelAsync(id, reason, rowVersion, CurrentActor), "The class was cancelled. Everyone who booked sees your reason.", RedirectToAction("Edit", new { id }));
        }

        // POST: /yogaclasses/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            var result = await Classes.DeleteAsync(id, rowVersion, CurrentActor);
            return Finish(result, "The class was deleted.", result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Edit", new { id }));
        }

        private ActionResult CreateView(YogaClassInput input)
        {
            ViewBag.Title = "New yoga class";
            return View("Editor", new YogaClassEditorViewModel { CanChange = true, Input = input });
        }

        private async Task<ActionResult> EditorView(int id, YogaClassInput input)
        {
            var c = await Classes.GetManageableAsync(id, CurrentActor);
            if (c == null)
            {
                return HttpNotFound();
            }

            var version = Convert.ToBase64String(c.RowVersion);
            ViewBag.Title = c.Title;
            return View("Editor", new YogaClassEditorViewModel
            {
                Class = c,
                RowVersion = version,
                CanChange = c.Status == YogaClassStatus.Draft || (c.Status == YogaClassStatus.Published && c.StartsAtUtc > DateTime.UtcNow),
                Participants = await Classes.GetParticipantsAsync(id, CurrentActor),
                Input = input ?? new YogaClassInput
                {
                    Title = c.Title,
                    Description = c.Description,
                    Style = c.Style,
                    Difficulty = c.Difficulty,
                    StartsAt = YogaRules.ToIndia(c.StartsAtUtc),
                    DurationMinutes = c.DurationMinutes,
                    Capacity = c.Capacity,
                    Price = c.Price,
                    IsOnline = c.IsOnline,
                    Location = c.Location,
                    MeetingUrl = c.MeetingUrl,
                    RowVersion = version
                }
            });
        }
    }
}
