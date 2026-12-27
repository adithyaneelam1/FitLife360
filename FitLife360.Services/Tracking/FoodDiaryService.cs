using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Foods;

namespace FitLife360.Services.Tracking
{
    /// <summary>What a person ate. Only foods the encyclopedia shows publicly (published, verified nutrition) can be added.</summary>
    public class FoodDiaryService : TrackingServiceBase
    {
        private const string CarbohydrateCode = "CARBOHYDRATE";
        private const string FatCode = "FAT_TOTAL";

        public FoodDiaryService(FitLife360DbContext db)
            : base(db)
        {
        }

        public async Task<FoodDiaryDay> GetDayAsync(DateTime date, Actor actor)
        {
            var entries = await Mine<FoodLogEntry>(actor).AsNoTracking().Where(e => e.LoggedOn == date).OrderBy(e => e.Meal).ThenBy(e => e.Id).ToListAsync();
            return new FoodDiaryDay { Date = date, Profile = await MyProfileAsync(actor), Entries = entries, Totals = new NutritionTotals(entries) };
        }

        public Task<FoodLogEntry> GetAsync(int id, Actor actor) => GetMineAsync<FoodLogEntry>(id, actor);

        /// <summary>Null when the food is not public.</summary>
        public Task<TrackableFood> GetFoodAsync(int foodId)
        {
            return (from f in PublicFoodQueries.PublicFoods(Db)
                    where f.Id == foodId
                    from p in f.NutritionProfiles
                    where p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified
                    select new TrackableFood
                    {
                        Id = f.Id,
                        Name = f.Name,
                        Slug = f.Slug,
                        SourceShortName = p.Source.ShortName,
                        CaloriesPer100g = p.Values.Where(v => v.Nutrient.Code == FoodSearchService.EnergyCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                        ProteinPer100g = p.Values.Where(v => v.Nutrient.Code == FoodSearchService.ProteinCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                        CarbohydratePer100g = p.Values.Where(v => v.Nutrient.Code == CarbohydrateCode).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                        FatPer100g = p.Values.Where(v => v.Nutrient.Code == FatCode).Select(v => (decimal?)v.Amount).FirstOrDefault()
                    }).FirstOrDefaultAsync();
        }

        public async Task<OperationResult> AddAsync(FoodLogInput input, Actor actor)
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

            var food = await GetFoodAsync(input.FoodId);
            if (food == null)
            {
                return OperationResult.NotFound("This food is not available.");
            }

            var entry = new FoodLogEntry
            {
                UserId = actor.UserId,
                FoodId = food.Id,
                FoodName = food.Name,
                CaloriesPer100g = food.CaloriesPer100g,
                ProteinPer100g = food.ProteinPer100g,
                CarbohydratePer100g = food.CarbohydratePer100g,
                FatPer100g = food.FatPer100g
            };
            Apply(entry, input);
            Db.FoodLogEntries.Add(entry);
            return await SaveChangesAsync();
        }

        /// <summary>Changes the day, meal or quantity; the food and its recorded values stay.</summary>
        public async Task<OperationResult> UpdateAsync(int id, FoodLogInput input, Actor actor)
        {
            var found = await FindMineAsync<FoodLogEntry>(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            var errors = CheckEntry(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            Apply(found.Value, input);
            return await SaveChangesAsync();
        }

        public Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor) => DeleteMineAsync<FoodLogEntry>(id, rowVersion, actor);

        private static void Apply(FoodLogEntry entry, FoodLogInput input)
        {
            entry.LoggedOn = input.LoggedOn.Value.Date;
            entry.Meal = input.Meal.Value;
            entry.Grams = decimal.Round(input.Grams.Value, 1, MidpointRounding.AwayFromZero);
        }
    }
}
