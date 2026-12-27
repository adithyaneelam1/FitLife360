using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Fitness
{
    /// <summary>The exercise library. Everyone reads published exercises; only Admins manage them.</summary>
    public class ExerciseService : FitnessServiceBase
    {
        public ExerciseService(FitLife360DbContext db)
            : base(db)
        {
        }

        public Task<PagedResult<Exercise>> SearchAsync(ExerciseCriteria criteria, bool publishedOnly = true)
        {
            var query = Db.Exercises.AsNoTracking().Where(e => e.IsPublished || !publishedOnly);
            var text = TextNormalizer.Truncate(TextNormalizer.Clean(criteria.Query), 100);
            if (text != null)
            {
                query = query.Where(e => e.Name.Contains(text));
            }

            if (criteria.Muscle.HasValue)
            {
                query = query.Where(e => e.PrimaryMuscleGroup == criteria.Muscle);
            }

            if (criteria.Equipment.HasValue)
            {
                query = query.Where(e => e.Equipment == criteria.Equipment);
            }

            if (criteria.Difficulty.HasValue)
            {
                query = query.Where(e => e.Difficulty == criteria.Difficulty);
            }

            return PageAsync(query.OrderBy(e => e.Name), criteria.Page);
        }

        /// <summary>Null when the exercise does not exist or is not published.</summary>
        public Task<Exercise> GetPublicAsync(string slug)
        {
            return Db.Exercises.AsNoTracking().SingleOrDefaultAsync(e => e.Slug == slug && e.IsPublished);
        }

        /// <summary>Published exercises to choose from when building a workout plan.</summary>
        public async Task<IReadOnlyList<Exercise>> ListPublishedAsync()
        {
            return await Db.Exercises.AsNoTracking().Where(e => e.IsPublished).OrderBy(e => e.Name).ToListAsync();
        }

        public Task<Exercise> GetAsync(int id) => Db.Exercises.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id);

        public async Task<OperationResult<int>> CreateAsync(ExerciseInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage exercises");
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var errors = await CheckExerciseAsync(0, input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var exercise = new Exercise { CreatedByUserId = actor.UserId, Slug = await UniqueSlugAsync(input.Name, Db.Exercises.Select(e => e.Slug)) };
            Apply(exercise, input, actor);
            Db.Exercises.Add(exercise);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(exercise.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int id, ExerciseInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage exercises");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var exercise = await Db.Exercises.SingleOrDefaultAsync(e => e.Id == id);
            if (exercise == null)
            {
                return OperationResult.NotFound("Exercise not found.");
            }

            var errors = await CheckExerciseAsync(id, input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var version = CheckVersion(exercise, exercise.RowVersion, input.RowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            Apply(exercise, input, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> SetPublishedAsync(int id, bool published, string rowVersion, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage exercises");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var exercise = await Db.Exercises.SingleOrDefaultAsync(e => e.Id == id);
            if (exercise == null)
            {
                return OperationResult.NotFound("Exercise not found.");
            }

            var version = CheckVersion(exercise, exercise.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            if (!published && await Db.WorkoutPlanExercises.AnyAsync(p => p.ExerciseId == id && p.WorkoutPlan.IsPublished))
            {
                return OperationResult.Conflict("A published workout plan uses this exercise. Unpublish the plan first.");
            }

            exercise.IsPublished = published;
            exercise.UpdatedByUserId = actor.UserId;
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage exercises");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var exercise = await Db.Exercises.SingleOrDefaultAsync(e => e.Id == id);
            if (exercise == null)
            {
                return OperationResult.NotFound("Exercise not found.");
            }

            var version = CheckVersion(exercise, exercise.RowVersion, rowVersion);
            if (!version.Succeeded)
            {
                return version;
            }

            if (await Db.WorkoutPlanExercises.AnyAsync(p => p.ExerciseId == id))
            {
                return OperationResult.Conflict("A workout plan uses this exercise, so it cannot be deleted. Unpublish it instead.");
            }

            Db.Exercises.Remove(exercise);
            return await SaveChangesAsync();
        }

        private async Task<List<string>> CheckExerciseAsync(int id, ExerciseInput input)
        {
            var errors = Check(input);
            var name = TextNormalizer.Clean(input?.Name);
            if (errors.Count == 0 && await Db.Exercises.AnyAsync(e => e.Name == name && e.Id != id))
            {
                errors.Add("An exercise with this name already exists.");
            }

            return errors;
        }

        private static void Apply(Exercise exercise, ExerciseInput input, Actor actor)
        {
            exercise.Name = TextNormalizer.Clean(input.Name);
            exercise.Instructions = CleanText(input.Instructions);
            exercise.SafetyNotes = CleanText(input.SafetyNotes);
            exercise.PrimaryMuscleGroup = input.PrimaryMuscleGroup.Value;
            exercise.Equipment = input.Equipment.Value;
            exercise.Difficulty = input.Difficulty.Value;
            exercise.VideoUrl = TextNormalizer.Clean(input.VideoUrl);
            exercise.UpdatedByUserId = actor.UserId;
        }
    }
}
