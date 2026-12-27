using System;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Core.Common;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Workout plan management for approved trainers (their own plans) and Admins (all plans).</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class WorkoutPlansController : AppControllerBase
    {
        private WorkoutPlanService Plans => new WorkoutPlanService(Db);

        // GET: /workoutplans
        public async Task<ActionResult> Index(int page = 1)
        {
            ViewBag.Title = "Manage workout plans";
            return View(new ManagedPlansViewModel { CanCreate = await Plans.CanCreateAsync(CurrentActor), Plans = await Plans.ListManageableAsync(CurrentActor, page) });
        }

        // GET: /workoutplans/create
        public async Task<ActionResult> Create()
        {
            if (!await Plans.CanCreateAsync(CurrentActor))
            {
                return Forbidden();
            }

            ViewBag.Title = "New workout plan";
            return View("Editor", new WorkoutPlanEditorViewModel { Input = new WorkoutPlanInput() });
        }

        // POST: /workoutplans/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] WorkoutPlanInput input)
        {
            if (!await Plans.CanCreateAsync(CurrentActor))
            {
                return Forbidden();
            }

            if (ModelState.IsValid)
            {
                var result = await Plans.CreateAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The plan was created as a draft. Now add exercises to each day.");
                    return RedirectToAction("Edit", new { id = result.Value });
                }

                AddErrors(result);
            }

            ViewBag.Title = "New workout plan";
            return View("Editor", new WorkoutPlanEditorViewModel { Input = input });
        }

        // GET: /workoutplans/edit/5
        public Task<ActionResult> Edit(int id) => EditorView(id, null, null);

        // POST: /workoutplans/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] WorkoutPlanInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Plans.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The plan was saved.");
                    return RedirectToAction("Edit", new { id });
                }

                AddErrors(result);
            }

            return await EditorView(id, input, null);
        }

        // POST: /workoutplans/addexercise/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> AddExercise(int id, [Bind(Prefix = "NewExercise")] PlanExerciseInput input, string rowVersion)
        {
            if (ModelState.IsValid)
            {
                var result = await Plans.AddExerciseAsync(id, input, rowVersion, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The exercise was added.");
                    return RedirectToAction("Edit", new { id });
                }

                AddErrors(result);
            }

            return await EditorView(id, null, input);
        }

        // POST: /workoutplans/removeexercise/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveExercise(int id, int rowId, string rowVersion)
        {
            return Finish(await Plans.RemoveExerciseAsync(id, rowId, rowVersion, CurrentActor), "The exercise was removed.", RedirectToAction("Edit", new { id }));
        }

        // POST: /workoutplans/setpublished/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SetPublished(int id, bool published, string rowVersion)
        {
            var result = await Plans.SetPublishedAsync(id, published, rowVersion, CurrentActor);
            return Finish(result, published ? "The plan is public." : "The plan is a draft again.", RedirectToAction("Edit", new { id }));
        }

        // POST: /workoutplans/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            OperationResult result = await Plans.DeleteAsync(id, rowVersion, CurrentActor);
            return Finish(result, "The plan was deleted.", result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Edit", new { id }));
        }

        private async Task<ActionResult> EditorView(int id, WorkoutPlanInput input, PlanExerciseInput newExercise)
        {
            var plan = await Plans.GetManageableAsync(id, CurrentActor);
            if (plan == null)
            {
                return HttpNotFound();
            }

            var version = Convert.ToBase64String(plan.RowVersion);
            ViewBag.Title = plan.Name;
            return View("Editor", new WorkoutPlanEditorViewModel
            {
                Plan = plan,
                RowVersion = version,
                NewExercise = newExercise ?? new PlanExerciseInput { DayNumber = 1, Sets = 3 },
                ExerciseOptions = (await new ExerciseService(Db).ListPublishedAsync()).Select(e => new SelectListItem { Value = e.Id.ToString(), Text = e.Name }).ToList(),
                Input = input ?? new WorkoutPlanInput
                {
                    Name = plan.Name,
                    Description = plan.Description,
                    Goal = plan.Goal,
                    Difficulty = plan.Difficulty,
                    DurationWeeks = plan.DurationWeeks,
                    DaysPerWeek = plan.DaysPerWeek,
                    RowVersion = version
                }
            });
        }
    }
}
