using System;
using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>Gym owners: register gyms, edit them, manage plans and answer membership requests.</summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public class MyGymsController : AppControllerBase
    {
        private GymService Gyms => new GymService(Db);

        private GymMembershipService Memberships => new GymMembershipService(Db);

        // GET: /mygyms
        public async Task<ActionResult> Index()
        {
            ViewBag.Title = "My gyms";
            return View(await Gyms.GetOwnedAsync(CurrentActor));
        }

        // GET: /mygyms/register
        public ActionResult Register()
        {
            ViewBag.Title = "Register a gym";
            return View("GymForm", new GymInput());
        }

        // POST: /mygyms/register
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Register(GymInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Gyms.RegisterAsync(input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("Your gym was submitted. It becomes public after an Admin approves it; you can add membership plans now.");
                    return RedirectToAction("Manage", new { id = result.Value });
                }

                AddErrors(result);
            }

            ViewBag.Title = "Register a gym";
            return View("GymForm", input);
        }

        // GET: /mygyms/manage/5
        public async Task<ActionResult> Manage(int id)
        {
            var dashboard = await Gyms.GetDashboardAsync(id, CurrentActor);
            if (dashboard == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = dashboard.Gym.Name;
            return View(dashboard);
        }

        // GET: /mygyms/edit/5
        public async Task<ActionResult> Edit(int id)
        {
            var gym = await Gyms.GetOwnAsync(id, CurrentActor);
            if (gym == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit gym";
            ViewBag.GymId = id;
            return View("GymForm", new GymInput
            {
                Name = gym.Name,
                Description = gym.Description,
                AddressLine = gym.AddressLine,
                City = gym.City,
                State = gym.State,
                PostalCode = gym.PostalCode,
                Phone = gym.Phone,
                Email = gym.Email,
                WebsiteUrl = gym.WebsiteUrl,
                OpeningHours = gym.OpeningHours,
                RowVersion = Convert.ToBase64String(gym.RowVersion)
            });
        }

        // POST: /mygyms/edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(int id, GymInput input)
        {
            if (await Gyms.GetOwnAsync(id, CurrentActor) == null)
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var result = await Gyms.UpdateAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The gym was saved.");
                    return RedirectToAction("Manage", new { id });
                }

                AddErrors(result);
            }

            ViewBag.Title = "Edit gym";
            ViewBag.GymId = id;
            return View("GymForm", input);
        }

        // GET: /mygyms/addplan/5 (gym id)
        public Task<ActionResult> AddPlan(int id) => AddPlanView(id, new MembershipPlanInput());

        // POST: /mygyms/addplan/5 (gym id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> AddPlan(int id, [Bind(Prefix = "Input")] MembershipPlanInput input)
        {
            if (ModelState.IsValid)
            {
                var result = await Memberships.AddPlanAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The plan was added.");
                    return RedirectToAction("Manage", new { id });
                }

                AddErrors(result);
            }

            return await AddPlanView(id, input);
        }

        // GET: /mygyms/editplan/5 (plan id)
        public Task<ActionResult> EditPlan(int id) => EditPlanView(id, null);

        // POST: /mygyms/editplan/5 (plan id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> EditPlan(int id, [Bind(Prefix = "Input")] MembershipPlanInput input)
        {
            var plan = await Memberships.GetOwnPlanAsync(id, CurrentActor);
            if (plan == null)
            {
                return HttpNotFound();
            }

            if (ModelState.IsValid)
            {
                var result = await Memberships.UpdatePlanAsync(id, input, CurrentActor);
                if (result.Succeeded)
                {
                    FlashSuccess("The plan was saved. Existing memberships keep their agreed price.");
                    return RedirectToAction("Manage", new { id = plan.GymId });
                }

                AddErrors(result);
            }

            return await EditPlanView(id, input);
        }

        // POST: /mygyms/setplanactive/5 (plan id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> SetPlanActive(int id, int gymId, bool active, string rowVersion)
        {
            var result = await Memberships.SetPlanActiveAsync(id, active, rowVersion, CurrentActor);
            return Finish(result, active ? "The plan is offered again." : "The plan is hidden from new members.", RedirectToAction("Manage", new { id = gymId }));
        }

        // POST: /mygyms/deleteplan/5 (plan id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> DeletePlan(int id, int gymId, string rowVersion)
        {
            return Finish(await Memberships.DeletePlanAsync(id, rowVersion, CurrentActor), "The plan was deleted.", RedirectToAction("Manage", new { id = gymId }));
        }

        // POST: /mygyms/approve/5 (membership id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Approve(int id, int gymId, DateTime? startsOn, string rowVersion)
        {
            return Finish(await Memberships.ApproveAsync(id, startsOn, rowVersion, CurrentActor), "The membership was approved.", RedirectToAction("Manage", new { id = gymId }));
        }

        // POST: /mygyms/endmembership/5 (membership id): rejects a request or cancels an active membership
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> EndMembership(int id, int gymId, string note, string rowVersion)
        {
            return Finish(await Memberships.EndByOwnerAsync(id, note, rowVersion, CurrentActor), "The membership was updated and the member can see your reason.", RedirectToAction("Manage", new { id = gymId }));
        }

        // POST: /mygyms/removetrainer/5 (gym id)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> RemoveTrainer(int id, int trainerId)
        {
            return Finish(await Gyms.RemoveTrainerAsync(id, trainerId, CurrentActor), "The trainer is no longer listed at your gym.", RedirectToAction("Manage", new { id }));
        }

        private async Task<ActionResult> AddPlanView(int gymId, MembershipPlanInput input)
        {
            var gym = await Gyms.GetOwnAsync(gymId, CurrentActor);
            if (gym == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Add membership plan";
            return View("PlanForm", new MembershipPlanFormViewModel { GymId = gymId, GymName = gym.Name, Input = input });
        }

        private async Task<ActionResult> EditPlanView(int planId, MembershipPlanInput input)
        {
            var plan = await Memberships.GetOwnPlanAsync(planId, CurrentActor);
            if (plan == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = "Edit membership plan";
            return View("PlanForm", new MembershipPlanFormViewModel
            {
                GymId = plan.GymId,
                GymName = plan.Gym.Name,
                Input = input ?? new MembershipPlanInput
                {
                    Name = plan.Name,
                    Description = plan.Description,
                    DurationMonths = plan.DurationMonths,
                    Price = plan.Price,
                    RowVersion = Convert.ToBase64String(plan.RowVersion)
                }
            });
        }
    }
}
