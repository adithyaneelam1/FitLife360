using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Exercise library management (Admins only).</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    public class ExercisesController : AdminControllerBase
    {
        private ExerciseService Exercises => new ExerciseService(Db);

        // GET: /admin/exercises
        public async Task<ActionResult> Index(ExerciseCriteria criteria)
        {
            ViewBag.Title = "Exercises";
            return View(new ExerciseAdminViewModel { Criteria = criteria, Results = await Exercises.SearchAsync(criteria, publishedOnly: false) });
        }

        // GET: /admin/exercises/create
        public ActionResult Create()
        {
            ViewBag.Title = "Add exercise";
            return View("Edit", new ExerciseFormViewModel { Input = new ExerciseInput() });
        }

        // POST: /admin/exercises/create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create([Bind(Prefix = "Input")] ExerciseInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Exercises.CreateAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The exercise was saved as a draft. Publish it to show it in the library.");
                    return RedirectToAction("Edit", new { id = result.Value });
                }

                AddErrors(result);
            }

            ViewBag.Title = "Add exercise";
            return View("Edit", new ExerciseFormViewModel { Input = input });
        }

        // GET: /admin/exercises/edit/5
        public Task<ActionResult> Edit(int id) => EditView(id, null);

        // POST: /admin/exercises/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, [Bind(Prefix = "Input")] ExerciseInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Exercises.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The exercise was saved.");
                    return RedirectToAction("Edit", new { id });
                }

                AddErrors(result);
            }

            return await EditView(id, input);
        }

        // POST: /admin/exercises/setpublished/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SetPublished(int id, bool published, string rowVersion)
        {
            var result = await Exercises.SetPublishedAsync(id, published, rowVersion, CurrentActor);
            return Finish(result, published ? "The exercise is published." : "The exercise is a draft again.", RedirectToAction("Edit", new { id }));
        }

        // POST: /admin/exercises/delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id, string rowVersion)
        {
            var result = await Exercises.DeleteAsync(id, rowVersion, CurrentActor);
            return Finish(result, "The exercise was deleted.", result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Edit", new { id }));
        }

        private async Task<ActionResult> EditView(int id, ExerciseInput input)
        {
            var exercise = await Exercises.GetAsync(id);
            if (exercise == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = exercise.Name;
            return View("Edit", new ExerciseFormViewModel
            {
                Exercise = exercise,
                Input = input ?? new ExerciseInput
                {
                    Name = exercise.Name,
                    Instructions = exercise.Instructions,
                    SafetyNotes = exercise.SafetyNotes,
                    PrimaryMuscleGroup = exercise.PrimaryMuscleGroup,
                    Equipment = exercise.Equipment,
                    Difficulty = exercise.Difficulty,
                    VideoUrl = exercise.VideoUrl,
                    RowVersion = Convert.ToBase64String(exercise.RowVersion)
                }
            });
        }
    }
}
