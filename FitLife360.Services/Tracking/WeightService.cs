using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;

namespace FitLife360.Services.Tracking
{
    /// <summary>A person's own weight history: one weight per day.</summary>
    public class WeightService : TrackingServiceBase
    {
        private const string DuplicateMessage = "You already recorded a weight for this date. Edit that one instead.";

        public WeightService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>Newest first.</summary>
        public Task<PagedResult<WeightEntry>> ListAsync(Actor actor, int page)
        {
            return PageAsync(Mine<WeightEntry>(actor).AsNoTracking().OrderByDescending(e => e.LoggedOn), page);
        }

        /// <summary>The latest weights, oldest first, for a chart.</summary>
        public async Task<IReadOnlyList<WeightEntry>> GetRecentAsync(Actor actor, int count = 90)
        {
            var newest = await Mine<WeightEntry>(actor).AsNoTracking().OrderByDescending(e => e.LoggedOn).Take(count).ToListAsync();
            newest.Reverse();
            return newest;
        }

        public Task<WeightEntry> GetAsync(int id, Actor actor) => GetMineAsync<WeightEntry>(id, actor);

        public async Task<OperationResult> AddAsync(WeightInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var entry = new WeightEntry { UserId = actor.UserId };
            var applied = await ApplyAsync(entry, input, actor);
            if (!applied.Succeeded)
            {
                return applied;
            }

            Db.WeightEntries.Add(entry);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> UpdateAsync(int id, WeightInput input, Actor actor)
        {
            var found = await FindMineAsync<WeightEntry>(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var applied = await ApplyAsync(found.Value, input, actor);
            return applied.Succeeded ? await SaveChangesAsync() : applied;
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor) => DeleteMineAsync<WeightEntry>(id, rowVersion, actor);

        private async Task<OperationResult> ApplyAsync(WeightEntry entry, WeightInput input, Actor actor)
        {
            var errors = CheckEntry(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var date = input.LoggedOn.Value.Date;
            if (await Mine<WeightEntry>(actor).AnyAsync(e => e.LoggedOn == date && e.Id != entry.Id))
            {
                return OperationResult.Invalid(DuplicateMessage);
            }

            entry.LoggedOn = date;
            entry.WeightKg = decimal.Round(input.WeightKg.Value, 2);
            return OperationResult.Success();
        }
    }
}
