using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Services.Fitness;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Admin review of public listings: a queue per status and one review page.</summary>
    [FitLifeAuthorize(Roles = RoleNames.Admin)]
    public abstract class ListingReviewControllerBase : AdminControllerBase
    {
        private readonly string _plural;

        protected ListingReviewControllerBase(string plural)
        {
            _plural = plural;
        }

        protected abstract Task<PagedResult<ListingRow>> ListAsync(ListingStatus status, int page);

        protected abstract Task<ListingReviewViewModel> FindAsync(int id);

        protected abstract Task<OperationResult> DecideAsync(int id, ListingStatus decision, string note, string rowVersion);

        // GET: /admin/{gyms|trainers}?status=&page=
        public async Task<ActionResult> Index(ListingStatus status = ListingStatus.Pending, int page = 1)
        {
            ViewBag.Title = _plural;
            return View("ListingQueue", new ListingQueueViewModel { Plural = _plural, Status = status, Results = await ListAsync(status, page) });
        }

        // GET: /admin/{gyms|trainers}/review/5
        public async Task<ActionResult> Review(int id)
        {
            var model = await FindAsync(id);
            if (model == null)
            {
                return HttpNotFound();
            }

            model.Plural = _plural;
            model.SubmittedBy = await Db.Users.Where(u => u.Id == model.UserId).Select(u => u.FirstName + " " + u.LastName + " (" + u.Email + ")").SingleOrDefaultAsync() ?? "Deleted account";
            ViewBag.Title = model.Name;
            return View("ListingReview", model);
        }

        // POST: /admin/{gyms|trainers}/review/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Review(int id, ListingStatus? decision, string note, string rowVersion)
        {
            if (!decision.HasValue)
            {
                return new HttpStatusCodeResult(400);
            }

            var result = await DecideAsync(id, decision.Value, note, rowVersion);
            return Finish(result, "The listing is now " + decision.Value.ToString().ToLowerInvariant() + ".",
                result.Succeeded ? RedirectToAction("Index") : RedirectToAction("Review", new { id }));
        }

        protected static PagedResult<ListingRow> ToRows<T>(PagedResult<T> source, Func<T, ListingRow> map)
        {
            return new PagedResult<ListingRow> { Items = source.Items.Select(map).ToList(), Page = source.Page, PageSize = source.PageSize, TotalCount = source.TotalCount };
        }

        protected static KeyValuePair<string, string> Field(string label, string value) => new KeyValuePair<string, string>(label, value);
    }

    public class GymsController : ListingReviewControllerBase
    {
        public GymsController()
            : base("Gyms")
        {
        }

        private GymService Gyms => new GymService(Db);

        protected override async Task<PagedResult<ListingRow>> ListAsync(ListingStatus status, int page)
        {
            return ToRows(await Gyms.ListForReviewAsync(status, page), g => new ListingRow { Id = g.Id, Name = g.Name, City = g.City, SubmittedAtUtc = g.CreatedAtUtc });
        }

        protected override async Task<ListingReviewViewModel> FindAsync(int id)
        {
            var g = await Gyms.GetForReviewAsync(id);
            return g == null ? null : new ListingReviewViewModel
            {
                Id = g.Id,
                Name = g.Name,
                Status = g.Status,
                UserId = g.OwnerUserId,
                SubmittedAtUtc = g.CreatedAtUtc,
                ReviewNote = g.ReviewNote,
                ReviewedAtUtc = g.ReviewedAtUtc,
                RowVersion = Convert.ToBase64String(g.RowVersion),
                Fields = new[]
                {
                    Field("Address", string.Join(", ", new[] { g.AddressLine, g.City, g.State, g.PostalCode }.Where(p => p != null))),
                    Field("Phone", g.Phone), Field("Email", g.Email), Field("Website", g.WebsiteUrl),
                    Field("Opening hours", g.OpeningHours), Field("Description", g.Description)
                }
            };
        }

        protected override Task<OperationResult> DecideAsync(int id, ListingStatus decision, string note, string rowVersion)
        {
            return Gyms.ReviewAsync(id, decision, note, rowVersion, CurrentActor);
        }
    }

    public class TrainersController : ListingReviewControllerBase
    {
        public TrainersController()
            : base("Trainers")
        {
        }

        private TrainerService Trainers => new TrainerService(Db);

        protected override async Task<PagedResult<ListingRow>> ListAsync(ListingStatus status, int page)
        {
            return ToRows(await Trainers.ListForReviewAsync(status, page), t => new ListingRow { Id = t.Id, Name = t.DisplayName, City = t.City, SubmittedAtUtc = t.CreatedAtUtc });
        }

        protected override async Task<ListingReviewViewModel> FindAsync(int id)
        {
            var t = await Trainers.GetForReviewAsync(id);
            return t == null ? null : new ListingReviewViewModel
            {
                Id = t.Id,
                Name = t.DisplayName,
                Status = t.Status,
                UserId = t.UserId,
                SubmittedAtUtc = t.CreatedAtUtc,
                ReviewNote = t.ReviewNote,
                ReviewedAtUtc = t.ReviewedAtUtc,
                RowVersion = Convert.ToBase64String(t.RowVersion),
                Fields = new[]
                {
                    Field("City", t.City), Field("Gym", t.Gym?.Name), Field("Experience", t.YearsOfExperience.HasValue ? t.YearsOfExperience + " years" : null),
                    Field("Specialties", t.Specialties), Field("Certifications", t.Certifications), Field("About", t.Bio)
                }
            };
        }

        protected override Task<OperationResult> DecideAsync(int id, ListingStatus decision, string note, string rowVersion)
        {
            return Trainers.ReviewAsync(id, decision, note, rowVersion, CurrentActor);
        }
    }
}
