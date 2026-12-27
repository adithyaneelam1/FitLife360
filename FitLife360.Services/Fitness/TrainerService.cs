using System;
using System.Data.Entity;
using System.Linq;
using System.Collections.Generic;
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
    /// <summary>Trainer profiles: one per user, edited only by that user, public only when an Admin approved them.</summary>
    public class TrainerService : FitnessServiceBase
    {
        public TrainerService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>The single definition of a public trainer.</summary>
        internal static IQueryable<Trainer> PublicTrainers(FitLife360DbContext db)
        {
            return db.Trainers.AsNoTracking().Where(t => t.Status == ListingStatus.Approved);
        }

        public Task<PagedResult<Trainer>> SearchPublicAsync(string text, string city, int page)
        {
            var query = PublicTrainers(Db);
            text = TextNormalizer.Truncate(TextNormalizer.Clean(text), 100);
            if (text != null)
            {
                query = query.Where(t => t.DisplayName.Contains(text) || t.Specialties.Contains(text));
            }

            city = TextNormalizer.Clean(city);
            if (city != null)
            {
                query = query.Where(t => t.City == city);
            }

            return PageAsync(query.OrderBy(t => t.DisplayName).ThenBy(t => t.Id), page);
        }

        public async Task<IReadOnlyList<string>> GetPublicCitiesAsync()
        {
            return await PublicTrainers(Db).Where(t => t.City != null).Select(t => t.City).Distinct().OrderBy(c => c).ToListAsync();
        }

        /// <summary>Null when the trainer does not exist or is not approved.</summary>
        public async Task<TrainerPublicDetails> GetPublicAsync(string slug)
        {
            var trainer = await PublicTrainers(Db).SingleOrDefaultAsync(t => t.Slug == slug);
            return trainer == null ? null : new TrainerPublicDetails
            {
                Trainer = trainer,
                Gym = await GymService.PublicGyms(Db).SingleOrDefaultAsync(g => g.Id == trainer.GymId),
                Plans = await WorkoutPlanService.PublicPlans(Db).Where(p => p.TrainerId == trainer.Id).OrderBy(p => p.Name).ToListAsync()
            };
        }

        /// <summary>Null when the user has no profile yet.</summary>
        public Task<Trainer> GetMineAsync(Actor actor)
        {
            return Db.Trainers.AsNoTracking().SingleOrDefaultAsync(t => t.UserId == actor.UserId);
        }

        /// <summary>
        /// Creates or updates the actor's own profile. New profiles are Pending; changing the name or the
        /// certifications of an approved profile, or anything on a rejected one, sends it back for review.
        /// </summary>
        public async Task<OperationResult> SaveMineAsync(TrainerInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var trainer = await Db.Trainers.SingleOrDefaultAsync(t => t.UserId == actor.UserId);
            if (input.GymId.HasValue && input.GymId != trainer?.GymId && !await GymService.PublicGyms(Db).AnyAsync(g => g.Id == input.GymId))
            {
                return OperationResult.Invalid("Choose a gym from the list.");
            }

            var claims = trainer == null ? null : Claims(trainer);
            if (trainer == null)
            {
                trainer = new Trainer { UserId = actor.UserId, Slug = await UniqueSlugAsync(input.DisplayName, Db.Trainers.Select(t => t.Slug)) };
                Db.Trainers.Add(trainer);
            }
            else
            {
                var version = CheckVersion(trainer, trainer.RowVersion, input.RowVersion);
                if (!version.Succeeded)
                {
                    return version;
                }
            }

            trainer.DisplayName = TextNormalizer.Clean(input.DisplayName);
            trainer.Bio = CleanText(input.Bio);
            trainer.Specialties = TextNormalizer.Clean(input.Specialties);
            trainer.Certifications = CleanText(input.Certifications);
            trainer.YearsOfExperience = input.YearsOfExperience;
            trainer.City = TextNormalizer.Clean(input.City);
            trainer.GymId = input.GymId;
            if (trainer.Status == ListingStatus.Rejected || (trainer.Status == ListingStatus.Approved && Claims(trainer) != claims))
            {
                trainer.Status = ListingStatus.Pending;
                trainer.ReviewNote = null;
            }

            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------ Admin review

        public Task<PagedResult<Trainer>> ListForReviewAsync(ListingStatus status, int page)
        {
            return PageAsync(Db.Trainers.AsNoTracking().Where(t => t.Status == status).OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.Id), page);
        }

        public Task<Trainer> GetForReviewAsync(int trainerId)
        {
            return Db.Trainers.AsNoTracking().Include(t => t.Gym).SingleOrDefaultAsync(t => t.Id == trainerId);
        }

        public async Task<OperationResult> ReviewAsync(int trainerId, ListingStatus decision, string note, string rowVersion, Actor actor)
        {
            var auth = RequireAdmin(actor, "review listings");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var trainer = await Db.Trainers.SingleOrDefaultAsync(t => t.Id == trainerId);
            if (trainer == null)
            {
                return OperationResult.NotFound("Trainer not found.");
            }

            var version = CheckVersion(trainer, trainer.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            note = TextNormalizer.Clean(note);
            var error = ReviewError(trainer.Status, decision, note);
            if (error != null)
            {
                return OperationResult.Invalid(error);
            }

            trainer.Status = decision;
            trainer.ReviewNote = note;
            trainer.ReviewedByUserId = actor.UserId;
            trainer.ReviewedAtUtc = DateTime.UtcNow;
            return await SaveChangesAsync();
        }

        private static string Claims(Trainer trainer) => trainer.DisplayName + "|" + trainer.Certifications;
    }
}
