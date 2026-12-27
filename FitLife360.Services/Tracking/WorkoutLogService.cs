using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Tracking
{
    /// <summary>Completed workouts, optionally linked to a public workout plan and a published exercise.</summary>
    public class WorkoutLogService : TrackingServiceBase
    {
        public WorkoutLogService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>Newest first.</summary>
        public Task<PagedResult<WorkoutLog>> ListAsync(Actor actor, int page)
        {
            return PageAsync(Mine<WorkoutLog>(actor).AsNoTracking().OrderByDescending(e => e.LoggedOn).ThenByDescending(e => e.Id), page);
        }

        public Task<WorkoutLog> GetAsync(int id, Actor actor) => GetMineAsync<WorkoutLog>(id, actor);

        public async Task<IReadOnlyList<WorkoutPlan>> ListPlansAsync() => await WorkoutPlanService.PublicPlans(Db).OrderBy(p => p.Name).ToListAsync();

        public async Task<OperationResult> AddAsync(WorkoutLogInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var log = new WorkoutLog { UserId = actor.UserId };
            var applied = await ApplyAsync(log, input);
            if (!applied.Succeeded)
            {
                return applied;
            }

            Db.WorkoutLogs.Add(log);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> UpdateAsync(int id, WorkoutLogInput input, Actor actor)
        {
            var found = await FindMineAsync<WorkoutLog>(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var applied = await ApplyAsync(found.Value, input);
            return applied.Succeeded ? await SaveChangesAsync() : applied;
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor) => DeleteMineAsync<WorkoutLog>(id, rowVersion, actor);

        private async Task<OperationResult> ApplyAsync(WorkoutLog log, WorkoutLogInput input)
        {
            var errors = CheckEntry(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            // An unchanged link stays valid even if the plan or exercise was unpublished since.
            var planName = log.PlanName;
            if (input.WorkoutPlanId != log.WorkoutPlanId)
            {
                planName = input.WorkoutPlanId == null ? null
                    : await WorkoutPlanService.PublicPlans(Db).Where(p => p.Id == input.WorkoutPlanId).Select(p => p.Name).SingleOrDefaultAsync();
                if (input.WorkoutPlanId != null && planName == null)
                {
                    return OperationResult.Invalid("This workout plan is not available.");
                }
            }

            var exerciseName = log.ExerciseName;
            if (input.ExerciseId != log.ExerciseId)
            {
                exerciseName = input.ExerciseId == null ? null
                    : await Db.Exercises.Where(e => e.Id == input.ExerciseId && e.IsPublished).Select(e => e.Name).SingleOrDefaultAsync();
                if (input.ExerciseId != null && exerciseName == null)
                {
                    return OperationResult.Invalid("This exercise is not available.");
                }
            }

            var name = TextNormalizer.Clean(input.Name);
            if (name == null && planName == null && exerciseName == null)
            {
                return OperationResult.Invalid("Choose a workout plan or an exercise, or enter your own name.");
            }

            log.LoggedOn = input.LoggedOn.Value.Date;
            log.WorkoutPlanId = input.WorkoutPlanId;
            log.PlanName = planName;
            log.ExerciseId = input.ExerciseId;
            log.ExerciseName = exerciseName;
            log.Name = name;
            log.DurationMinutes = input.DurationMinutes.Value;
            log.Notes = CleanText(input.Notes);
            return OperationResult.Success();
        }
    }
}
