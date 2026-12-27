using System;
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
    public class WaterService : TrackingServiceBase
    {
        public WaterService(FitLife360DbContext db)
            : base(db)
        {
        }

        public async Task<WaterDay> GetDayAsync(DateTime date, Actor actor)
        {
            return new WaterDay
            {
                Date = date,
                Profile = await MyProfileAsync(actor),
                Entries = await Mine<WaterEntry>(actor).AsNoTracking().Where(e => e.LoggedOn == date).OrderBy(e => e.Id).ToListAsync()
            };
        }

        public async Task<OperationResult> AddAsync(WaterInput input, Actor actor)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var errors = CheckEntry(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var date = input.LoggedOn.Value.Date;
            var total = await Mine<WaterEntry>(actor).Where(e => e.LoggedOn == date).SumAsync(e => (int?)e.AmountMl) ?? 0;
            if (total + input.AmountMl > TrackingRules.MaxWaterPerDayMl)
            {
                return OperationResult.Invalid("That would be more than 10 litres in one day. Check the amounts.");
            }

            Db.WaterEntries.Add(new WaterEntry { UserId = actor.UserId, LoggedOn = date, AmountMl = input.AmountMl.Value });
            return await SaveChangesAsync();
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor) => DeleteMineAsync<WaterEntry>(id, rowVersion, actor);
    }
}
