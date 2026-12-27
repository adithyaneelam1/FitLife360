using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Diet
{
    /// <summary>
    /// Admins confirm where a food comes from and which allergens it has. Nothing is suggested or worked
    /// out from the category, and the food record itself is not changed.
    /// </summary>
    public class FoodDietService : FitnessServiceBase
    {
        public FoodDietService(FitLife360DbContext db)
            : base(db)
        {
        }

        public Task<PagedResult<FoodDietRow>> ListAsync(string query, bool onlyNotConfirmed, int page)
        {
            var rows = from f in Db.Foods.AsNoTracking()
                       where f.Status != FoodStatus.Archived
                       join i in Db.FoodDietInfo on f.Id equals i.FoodId into infos
                       from info in infos.DefaultIfEmpty()
                       select new FoodDietRow
                       {
                           FoodId = f.Id,
                           Name = f.Name,
                           CategoryName = f.FoodCategory.Name,
                           Status = f.Status,
                           Origin = info == null ? null : (FoodOrigin?)info.Origin,
                           Allergens = info == null ? null : (Allergens?)info.Allergens
                       };
            query = CleanText(query);
            rows = query == null ? rows : rows.Where(r => r.Name.Contains(query));
            return PageAsync((onlyNotConfirmed ? rows.Where(r => r.Origin == null) : rows).OrderBy(r => r.Name).ThenBy(r => r.FoodId), page, 20);
        }

        /// <summary>Null when nothing is confirmed yet.</summary>
        public Task<FoodDietInfo> GetAsync(int foodId) => Db.FoodDietInfo.AsNoTracking().SingleOrDefaultAsync(i => i.FoodId == foodId);

        public Task<string> GetFoodNameAsync(int foodId) => Db.Foods.Where(f => f.Id == foodId && f.Status != FoodStatus.Archived).Select(f => f.Name).SingleOrDefaultAsync();

        public async Task<OperationResult> ConfirmAsync(int foodId, FoodDietInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, "confirm diet and allergen information");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            var editable = CheckEditable(food);
            if (!editable.Succeeded)
            {
                return editable;
            }

            var errors = Check(input);
            var allergens = DietRules.Join(input?.Allergens);
            if (input?.Origin != null)
            {
                errors.AddRange(DietRules.Contradictions(input.Origin.Value, allergens));
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var info = await Db.FoodDietInfo.SingleOrDefaultAsync(i => i.FoodId == foodId);
            if (info == null)
            {
                info = Db.FoodDietInfo.Add(new FoodDietInfo { FoodId = foodId });
            }
            else
            {
                var version = CheckVersion(info, info.RowVersion, input.RowVersion);
                if (!version.Succeeded)
                {
                    return version;
                }
            }

            info.Origin = input.Origin.Value;
            info.Allergens = allergens;
            info.Basis = CleanText(input.Basis);
            info.ConfirmedByUserId = actor.UserId;
            info.ConfirmedAtUtc = DateTime.UtcNow;
            var names = DietRules.Split(allergens).Select(a => EnumText.Of(a)).ToList();
            Audit(food, FoodAuditAction.DietInfoConfirmed, actor, "Origin: " + EnumText.Of(info.Origin) + ". Allergens: " + (names.Count == 0 ? "none" : string.Join(", ", names)) + ". Based on: " + info.Basis);
            return await SaveChangesAsync();
        }
    }
}
