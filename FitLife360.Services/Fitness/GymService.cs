using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Fitness
{
    /// <summary>
    /// Gym listings. Any signed-in user can register a gym and manages only their own; another user's
    /// gym is reported as not found. Only Admins review, and only Approved gyms are ever public.
    /// </summary>
    public class GymService : FitnessServiceBase
    {
        public GymService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>The single definition of a public gym.</summary>
        internal static IQueryable<Gym> PublicGyms(FitLife360DbContext db)
        {
            return db.Gyms.AsNoTracking().Where(g => g.Status == ListingStatus.Approved);
        }

        // ------------------------------------------------------------------ public

        public Task<PagedResult<GymCard>> SearchPublicAsync(string text, string city, int page)
        {
            var query = PublicGyms(Db);
            text = TextNormalizer.Truncate(TextNormalizer.Clean(text), 100);
            if (text != null)
            {
                query = query.Where(g => g.Name.Contains(text) || g.Description.Contains(text) || g.AddressLine.Contains(text) || g.City.Contains(text));
            }

            city = TextNormalizer.Clean(city);
            if (city != null)
            {
                query = query.Where(g => g.City == city);
            }

            return PageAsync(query.Select(g => new GymCard
            {
                Name = g.Name,
                Slug = g.Slug,
                City = g.City,
                State = g.State,
                Description = g.Description,
                PriceFrom = g.MembershipPlans.Where(p => p.IsActive).Min(p => (decimal?)p.Price)
            }).OrderBy(g => g.Name).ThenBy(g => g.Slug), page);
        }

        public async Task<IReadOnlyList<string>> GetPublicCitiesAsync()
        {
            return await PublicGyms(Db).Select(g => g.City).Distinct().OrderBy(c => c).ToListAsync();
        }

        /// <summary>Null when the gym does not exist or is not approved.</summary>
        public async Task<GymPublicDetails> GetPublicAsync(string slug)
        {
            var gym = await PublicGyms(Db).SingleOrDefaultAsync(g => g.Slug == slug);
            return gym == null ? null : new GymPublicDetails
            {
                Gym = gym,
                Plans = await Db.GymMembershipPlans.AsNoTracking().Where(p => p.GymId == gym.Id && p.IsActive).OrderBy(p => p.DurationMonths).ThenBy(p => p.Price).ToListAsync(),
                Trainers = await TrainerService.PublicTrainers(Db).Where(t => t.GymId == gym.Id).OrderBy(t => t.DisplayName).ToListAsync()
            };
        }

        /// <summary>Id and name of approved gyms, for the trainer form.</summary>
        public async Task<IReadOnlyList<Gym>> ListPublicAsync()
        {
            return await PublicGyms(Db).OrderBy(g => g.Name).ToListAsync();
        }

        // ------------------------------------------------------------------ owner

        public async Task<IReadOnlyList<OwnedGymSummary>> GetOwnedAsync(Actor actor)
        {
            var today = MembershipRules.Today;
            return await Db.Gyms.AsNoTracking().Where(g => g.OwnerUserId == actor.UserId).OrderBy(g => g.Name)
                .Select(g => new OwnedGymSummary
                {
                    Id = g.Id,
                    Name = g.Name,
                    City = g.City,
                    Status = g.Status,
                    ReviewNote = g.ReviewNote,
                    ActivePlans = g.MembershipPlans.Count(p => p.IsActive),
                    OpenRequests = Db.GymMemberships.Count(m => m.Plan.GymId == g.Id && m.Status == MembershipStatus.Requested),
                    CurrentMembers = Db.GymMemberships.Count(m => m.Plan.GymId == g.Id && m.Status == MembershipStatus.Active && m.StartsOn <= today && m.EndsOn >= today)
                }).ToListAsync();
        }

        /// <summary>Null unless the actor owns the gym.</summary>
        public Task<Gym> GetOwnAsync(int gymId, Actor actor)
        {
            return Db.Gyms.AsNoTracking().SingleOrDefaultAsync(g => g.Id == gymId && g.OwnerUserId == actor.UserId);
        }

        /// <summary>Null unless the actor owns the gym.</summary>
        public async Task<GymDashboard> GetDashboardAsync(int gymId, Actor actor)
        {
            var gym = await GetOwnAsync(gymId, actor);
            return gym == null ? null : new GymDashboard
            {
                Gym = gym,
                Plans = await Db.GymMembershipPlans.AsNoTracking().Where(p => p.GymId == gymId).OrderByDescending(p => p.IsActive).ThenBy(p => p.DurationMonths).ThenBy(p => p.Name).ToListAsync(),
                Memberships = await GymMembershipService.Rows(Db, Db.GymMemberships.Where(m => m.Plan.GymId == gymId)).ToListAsync(),
                Trainers = await Db.Trainers.AsNoTracking().Where(t => t.GymId == gymId && t.Status == ListingStatus.Approved).OrderBy(t => t.DisplayName).ToListAsync()
            };
        }

        public async Task<OperationResult<int>> RegisterAsync(GymInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var gym = new Gym { OwnerUserId = actor.UserId, Status = ListingStatus.Pending };
            Apply(gym, input);
            if (await Db.Gyms.AnyAsync(g => g.OwnerUserId == actor.UserId && g.Name == gym.Name && g.City == gym.City))
            {
                return OperationResult<int>.Invalid("You have already registered this gym.");
            }

            gym.Slug = await UniqueSlugAsync(gym.Name + " " + gym.City, Db.Gyms.Select(g => g.Slug));
            Db.Gyms.Add(gym);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(gym.Id) : OperationResult<int>.From(saved);
        }

        /// <summary>
        /// Changing an approved gym's name or address, or any change to a rejected gym, sends it back for
        /// review. A suspended gym stays suspended until an Admin restores it.
        /// </summary>
        public async Task<OperationResult> UpdateAsync(int gymId, GymInput input, Actor actor)
        {
            var gym = await FindOwnAsync(gymId, actor);
            if (gym == null)
            {
                return OperationResult.NotFound("Gym not found.");
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var version = CheckVersion(gym, gym.RowVersion, input.RowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            var identity = Identity(gym);
            Apply(gym, input);
            if (gym.Status == ListingStatus.Rejected || (gym.Status == ListingStatus.Approved && Identity(gym) != identity))
            {
                gym.Status = ListingStatus.Pending;
                gym.ReviewNote = null;
            }

            return await SaveChangesAsync();
        }

        /// <summary>Lets the owner remove a trainer who lists this gym as their workplace.</summary>
        public async Task<OperationResult> RemoveTrainerAsync(int gymId, int trainerId, Actor actor)
        {
            if (await FindOwnAsync(gymId, actor) == null)
            {
                return OperationResult.NotFound("Gym not found.");
            }

            var trainer = await Db.Trainers.SingleOrDefaultAsync(t => t.Id == trainerId && t.GymId == gymId);
            if (trainer == null)
            {
                return OperationResult.NotFound("Trainer not found at this gym.");
            }

            trainer.GymId = null;
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------ Admin review

        public Task<PagedResult<Gym>> ListForReviewAsync(ListingStatus status, int page)
        {
            return PageAsync(Db.Gyms.AsNoTracking().Where(g => g.Status == status).OrderBy(g => g.CreatedAtUtc).ThenBy(g => g.Id), page);
        }

        public Task<Gym> GetForReviewAsync(int gymId) => Db.Gyms.AsNoTracking().SingleOrDefaultAsync(g => g.Id == gymId);

        public async Task<OperationResult> ReviewAsync(int gymId, ListingStatus decision, string note, string rowVersion, Actor actor)
        {
            var auth = RequireAdmin(actor, "review listings");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var gym = await Db.Gyms.SingleOrDefaultAsync(g => g.Id == gymId);
            if (gym == null)
            {
                return OperationResult.NotFound("Gym not found.");
            }

            var version = CheckVersion(gym, gym.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            note = TextNormalizer.Clean(note);
            var error = ReviewError(gym.Status, decision, note);
            if (error != null)
            {
                return OperationResult.Invalid(error);
            }

            gym.Status = decision;
            gym.ReviewNote = note;
            gym.ReviewedByUserId = actor.UserId;
            gym.ReviewedAtUtc = DateTime.UtcNow;
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------

        private async Task<Gym> FindOwnAsync(int gymId, Actor actor)
        {
            return actor == null ? null : await Db.Gyms.SingleOrDefaultAsync(g => g.Id == gymId && g.OwnerUserId == actor.UserId);
        }

        private static string Identity(Gym gym) => string.Join("|", gym.Name, gym.AddressLine, gym.City, gym.State);

        private static void Apply(Gym gym, GymInput input)
        {
            gym.Name = TextNormalizer.Clean(input.Name);
            gym.Description = CleanText(input.Description);
            gym.AddressLine = TextNormalizer.Clean(input.AddressLine);
            gym.City = TextNormalizer.Clean(input.City);
            gym.State = TextNormalizer.Clean(input.State);
            gym.PostalCode = TextNormalizer.Clean(input.PostalCode);
            gym.Phone = TextNormalizer.Clean(input.Phone);
            gym.Email = TextNormalizer.Clean(input.Email);
            gym.WebsiteUrl = TextNormalizer.Clean(input.WebsiteUrl);
            gym.OpeningHours = CleanText(input.OpeningHours);
        }
    }
}
