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
    /// Workout plans. Approved trainers write and manage their own; Admins write FitLife360 plans (no
    /// trainer) and can manage every plan. The days and exercises of a published plan are fixed:
    /// unpublish it to change them. A trainer's plans are hidden while the trainer is not approved.
    /// </summary>
    public class WorkoutPlanService : FitnessServiceBase
    {
        public WorkoutPlanService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>The single definition of a public workout plan.</summary>
        internal static IQueryable<WorkoutPlan> PublicPlans(FitLife360DbContext db)
        {
            return db.WorkoutPlans.AsNoTracking().Where(p => p.IsPublished && (p.TrainerId == null || p.Trainer.Status == ListingStatus.Approved));
        }

        // ------------------------------------------------------------------ public

        public Task<PagedResult<WorkoutPlan>> SearchPublicAsync(WorkoutPlanCriteria criteria)
        {
            var query = PublicPlans(Db);
            var text = TextNormalizer.Truncate(TextNormalizer.Clean(criteria.Query), 100);
            if (text != null)
            {
                query = query.Where(p => p.Name.Contains(text) || p.Description.Contains(text));
            }

            if (criteria.Goal.HasValue)
            {
                query = query.Where(p => p.Goal == criteria.Goal);
            }

            if (criteria.Difficulty.HasValue)
            {
                query = query.Where(p => p.Difficulty == criteria.Difficulty);
            }

            return PageAsync(query.Include(p => p.Trainer).OrderBy(p => p.Name).ThenBy(p => p.Id), criteria.Page);
        }

        /// <summary>Null when the plan does not exist or is not public.</summary>
        public Task<WorkoutPlan> GetPublicAsync(string slug)
        {
            return PublicPlans(Db).Include(p => p.Trainer).Include(p => p.Exercises.Select(e => e.Exercise)).SingleOrDefaultAsync(p => p.Slug == slug);
        }

        // ------------------------------------------------------------------ management

        /// <summary>Admins, and trainers whose profile is approved.</summary>
        public async Task<bool> CanCreateAsync(Actor actor)
        {
            return actor != null && (actor.IsAdmin || await Db.Trainers.AnyAsync(t => t.UserId == actor.UserId && t.Status == ListingStatus.Approved));
        }

        public Task<PagedResult<WorkoutPlan>> ListManageableAsync(Actor actor, int page)
        {
            return PageAsync(Manageable(actor).AsNoTracking().Include(p => p.Trainer).OrderBy(p => p.Name).ThenBy(p => p.Id), page);
        }

        /// <summary>Null when the plan does not exist or the actor may not manage it.</summary>
        public Task<WorkoutPlan> GetManageableAsync(int id, Actor actor)
        {
            return Manageable(actor).AsNoTracking().Include(p => p.Exercises.Select(e => e.Exercise)).SingleOrDefaultAsync(p => p.Id == id);
        }

        public async Task<OperationResult<int>> CreateAsync(WorkoutPlanInput input, Actor actor)
        {
            if (!await CanCreateAsync(actor))
            {
                return OperationResult<int>.Forbidden("Only Admins and approved trainers can create workout plans.");
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var plan = new WorkoutPlan
            {
                // An Admin who is also an approved trainer publishes under their trainer name.
                TrainerId = await Db.Trainers.Where(t => t.UserId == actor.UserId && t.Status == ListingStatus.Approved).Select(t => (int?)t.Id).SingleOrDefaultAsync(),
                Slug = await UniqueSlugAsync(input.Name, Db.WorkoutPlans.Select(p => p.Slug)),
                CreatedByUserId = actor.UserId
            };
            Apply(plan, input, actor);
            Db.WorkoutPlans.Add(plan);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(plan.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int id, WorkoutPlanInput input, Actor actor)
        {
            var errors = Check(input);
            var found = await FindAsync(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var plan = found.Value;
            if (input.DaysPerWeek != plan.DaysPerWeek)
            {
                if (plan.IsPublished)
                {
                    return OperationResult.Conflict("Unpublish the plan before changing its days per week.");
                }

                if (plan.Exercises.Any(e => e.DayNumber > input.DaysPerWeek))
                {
                    return OperationResult.Invalid("Remove the exercises on the later days before reducing the days per week.");
                }
            }

            Apply(plan, input, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> AddExerciseAsync(int id, PlanExerciseInput input, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var plan = found.Value;
            if (plan.IsPublished)
            {
                return OperationResult.Conflict("Unpublish the plan before changing its exercises.");
            }

            var errors = Check(input);
            if (errors.Count == 0 && input.DayNumber > plan.DaysPerWeek)
            {
                errors.Add("This plan has only " + plan.DaysPerWeek + " day(s) per week.");
            }

            if (errors.Count == 0 && !await Db.Exercises.AnyAsync(e => e.Id == input.ExerciseId && e.IsPublished))
            {
                errors.Add("Choose an exercise from the library.");
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            plan.Exercises.Add(new WorkoutPlanExercise
            {
                ExerciseId = input.ExerciseId.Value,
                DayNumber = input.DayNumber.Value,
                SortOrder = plan.Exercises.Where(e => e.DayNumber == input.DayNumber).Select(e => e.SortOrder).DefaultIfEmpty(0).Max() + 1,
                Sets = input.Sets.Value,
                Reps = TextNormalizer.Clean(input.Reps)?.Replace(" ", string.Empty),
                DurationSeconds = input.DurationSeconds,
                RestSeconds = input.RestSeconds,
                Notes = TextNormalizer.Clean(input.Notes)
            });
            Touch(plan, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> RemoveExerciseAsync(int id, int rowId, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var plan = found.Value;
            if (plan.IsPublished)
            {
                return OperationResult.Conflict("Unpublish the plan before changing its exercises.");
            }

            var row = plan.Exercises.SingleOrDefault(e => e.Id == rowId);
            if (row == null)
            {
                return OperationResult.NotFound("Exercise not found in this plan.");
            }

            Db.WorkoutPlanExercises.Remove(row);
            Touch(plan, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> SetPublishedAsync(int id, bool published, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var plan = found.Value;
            if (published)
            {
                var emptyDays = Enumerable.Range(1, plan.DaysPerWeek).Except(plan.Exercises.Select(e => e.DayNumber)).ToList();
                if (emptyDays.Count > 0)
                {
                    return OperationResult.Invalid("Add at least one exercise to every day. Still empty: day " + string.Join(", ", emptyDays) + ".");
                }

                if (await Db.WorkoutPlanExercises.AnyAsync(e => e.WorkoutPlanId == id && !e.Exercise.IsPublished))
                {
                    return OperationResult.Invalid("This plan uses an exercise that is no longer in the library. Replace it first.");
                }
            }

            plan.IsPublished = published;
            Touch(plan, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            if (found.Value.IsPublished)
            {
                return OperationResult.Conflict("Unpublish the plan before deleting it.");
            }

            Db.WorkoutPlanExercises.RemoveRange(found.Value.Exercises.ToList());
            Db.WorkoutPlans.Remove(found.Value);
            return await SaveChangesAsync();
        }

        // ------------------------------------------------------------------

        private IQueryable<WorkoutPlan> Manageable(Actor actor)
        {
            var isAdmin = actor != null && actor.IsAdmin;
            var userId = actor?.UserId;
            return Db.WorkoutPlans.Where(p => isAdmin || (p.Trainer.UserId == userId && p.Trainer.Status == ListingStatus.Approved));
        }

        private async Task<OperationResult<WorkoutPlan>> FindAsync(int id, string rowVersion, Actor actor)
        {
            var plan = await Manageable(actor).Include(p => p.Exercises).SingleOrDefaultAsync(p => p.Id == id);
            if (plan == null)
            {
                return OperationResult<WorkoutPlan>.NotFound("Workout plan not found.");
            }

            var version = CheckVersion(plan, plan.RowVersion, rowVersion);
            return version.Succeeded ? OperationResult<WorkoutPlan>.Success(plan) : OperationResult<WorkoutPlan>.From(version);
        }

        /// <summary>Changes the plan row too, so its row version also protects its exercises.</summary>
        private static void Touch(WorkoutPlan plan, Actor actor)
        {
            plan.UpdatedByUserId = actor.UserId;
            plan.UpdatedAtUtc = DateTime.UtcNow;
        }

        private static void Apply(WorkoutPlan plan, WorkoutPlanInput input, Actor actor)
        {
            plan.Name = TextNormalizer.Clean(input.Name);
            plan.Description = CleanText(input.Description);
            plan.Goal = input.Goal.Value;
            plan.Difficulty = input.Difficulty.Value;
            plan.DurationWeeks = input.DurationWeeks.Value;
            plan.DaysPerWeek = input.DaysPerWeek.Value;
            plan.UpdatedByUserId = actor.UserId;
        }
    }
}
