using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Tracking;
using FitLife360.Services.Fitness;
using FitLife360.Services.Tracking;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>A person's completed workouts.</summary>
    public class WorkoutLogController : TrackingControllerBase
    {
        private WorkoutLogService Logs => new WorkoutLogService(Db);

        // GET: /workoutlog?page=
        public async Task<ActionResult> Index(int page = 1)
        {
            ViewBag.Title = "Workout log";
            return View(await Logs.ListAsync(CurrentActor, page));
        }

        // GET: /workoutlog/create?planId=&exerciseId=
        public Task<ActionResult> Create(int? planId, int? exerciseId)
        {
            return FormView(null, new WorkoutLogInput { LoggedOn = TrackingRules.Today, WorkoutPlanId = planId, ExerciseId = exerciseId });
        }

        // POST: /workoutlog/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] WorkoutLogInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Logs.AddAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The workout was saved. Well done!");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await FormView(null, input ?? new WorkoutLogInput());
        }

        // GET: /workoutlog/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /workoutlog/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] WorkoutLogInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Logs.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The workout was changed.");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /workoutlog/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            return Finish(await Logs.DeleteAsync(id, rowVersion, CurrentActor), "The workout was deleted.", RedirectToAction("Index"));
        }

        private async Task<ActionResult> EditView(int id, WorkoutLogInput input)
        {
            var log = await Logs.GetAsync(id, CurrentActor);
            return log == null ? HttpNotFound() : await FormView(log, input ?? new WorkoutLogInput
            {
                LoggedOn = log.LoggedOn,
                WorkoutPlanId = log.WorkoutPlanId,
                ExerciseId = log.ExerciseId,
                Name = log.Name,
                DurationMinutes = log.DurationMinutes,
                Notes = log.Notes,
                RowVersion = Convert.ToBase64String(log.RowVersion)
            });
        }

        private async Task<ActionResult> FormView(WorkoutLog log, WorkoutLogInput input)
        {
            ViewBag.Title = log == null ? "Log a workout" : "Edit workout";
            return View("Form", new WorkoutLogFormViewModel
            {
                Log = log,
                Input = input,
                Plans = Options((await Logs.ListPlansAsync()).Select(p => new KeyValuePair<int, string>(p.Id, p.Name)), log?.WorkoutPlanId, log?.PlanName),
                Exercises = Options((await new ExerciseService(Db).ListPublishedAsync()).Select(e => new KeyValuePair<int, string>(e.Id, e.Name)), log?.ExerciseId, log?.ExerciseName)
            });
        }

        /// <summary>The public items, plus the one already linked when it is no longer public.</summary>
        private static IReadOnlyList<SelectListItem> Options(IEnumerable<KeyValuePair<int, string>> items, int? currentId, string currentName)
        {
            var options = items.ToList();
            if (currentId.HasValue && options.All(o => o.Key != currentId))
            {
                options.Insert(0, new KeyValuePair<int, string>(currentId.Value, currentName));
            }

            return options.Select(o => new SelectListItem { Value = o.Key.ToString(), Text = o.Value }).ToList();
        }
    }
}
