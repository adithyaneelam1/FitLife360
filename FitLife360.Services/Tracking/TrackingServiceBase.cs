using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Tracking
{
    /// <summary>
    /// Private health records. Every read and write goes through <see cref="Mine{T}"/>, which knows only
    /// the owner: there is deliberately no Admin exception. Another person's record is "not found", so
    /// its existence is not revealed either.
    /// </summary>
    public abstract class TrackingServiceBase : FitnessServiceBase
    {
        protected TrackingServiceBase(FitLife360DbContext db)
            : base(db)
        {
        }

        protected IQueryable<T> Mine<T>(Actor actor) where T : PrivateRecord
        {
            var userId = actor?.UserId ?? string.Empty; // nobody owns records with an empty id
            return Db.Set<T>().Where(e => e.UserId == userId);
        }

        /// <summary>The person's height and goals; an empty, unsaved profile when there are none yet.</summary>
        protected async Task<TrackingProfile> MyProfileAsync(Actor actor)
        {
            var userId = actor?.UserId ?? string.Empty;
            return await Db.TrackingProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId) ?? new TrackingProfile { UserId = userId };
        }

        protected Task<T> GetMineAsync<T>(int id, Actor actor) where T : PrivateRecord
        {
            return Mine<T>(actor).AsNoTracking().SingleOrDefaultAsync(e => e.Id == id);
        }

        protected async Task<OperationResult<T>> FindMineAsync<T>(int id, string rowVersion, Actor actor) where T : PrivateRecord
        {
            var entry = await Mine<T>(actor).SingleOrDefaultAsync(e => e.Id == id);
            if (entry == null)
            {
                return OperationResult<T>.NotFound("Record not found.");
            }

            var version = CheckVersion(entry, entry.RowVersion, rowVersion);
            return version.Succeeded ? OperationResult<T>.Success(entry) : OperationResult<T>.From(version);
        }

        protected async Task<OperationResult> DeleteMineAsync<T>(int id, string rowVersion, Actor actor) where T : PrivateRecord
        {
            var found = await FindMineAsync<T>(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            Db.Set<T>().Remove(found.Value);
            return await SaveChangesAsync();
        }

        /// <summary>The input's own rules plus the date.</summary>
        protected static List<string> CheckEntry(TrackingInput input)
        {
            var errors = Check(input);
            var dateError = input?.LoggedOn == null ? null : TrackingRules.DateError(input.LoggedOn.Value, TrackingRules.Today);
            if (dateError != null)
            {
                errors.Add(dateError);
            }

            return errors;
        }
    }
}
