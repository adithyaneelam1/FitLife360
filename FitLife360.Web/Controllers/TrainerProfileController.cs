using System;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>The signed-in user's own trainer profile.</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class TrainerProfileController : AppControllerBase
    {
        private TrainerService Trainers => new TrainerService(Db);

        // GET: /trainerprofile
        public Task<ActionResult> Index() => ProfileView(null);

        // POST: /trainerprofile
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Index([Bind(Prefix = "Input")] TrainerInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Trainers.SaveMineAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your trainer profile was saved.");
                    return RedirectToAction("Index");
                }

                AddErrors(result);
            }

            return await ProfileView(input);
        }

        private async Task<ActionResult> ProfileView(TrainerInput input)
        {
            var trainer = await Trainers.GetMineAsync(CurrentActor);
            var gyms = (await new GymService(Db).ListPublicAsync()).Select(g => new SelectListItem { Value = g.Id.ToString(), Text = g.Name + ", " + g.City }).ToList();
            if (trainer?.GymId != null && gyms.All(g => g.Value != trainer.GymId.ToString()))
            {
                gyms.Add(new SelectListItem { Value = trainer.GymId.ToString(), Text = "Current gym (not public at the moment)" });
            }

            ViewBag.Title = "Trainer profile";
            return View("Index", new TrainerProfileViewModel
            {
                Status = trainer?.Status,
                ReviewNote = trainer?.ReviewNote,
                Slug = trainer?.Slug,
                Gyms = gyms,
                Input = input ?? (trainer == null ? new TrainerInput() : new TrainerInput
                {
                    DisplayName = trainer.DisplayName,
                    Bio = trainer.Bio,
                    Specialties = trainer.Specialties,
                    Certifications = trainer.Certifications,
                    YearsOfExperience = trainer.YearsOfExperience,
                    City = trainer.City,
                    GymId = trainer.GymId,
                    RowVersion = Convert.ToBase64String(trainer.RowVersion)
                })
            });
        }
    }
}
