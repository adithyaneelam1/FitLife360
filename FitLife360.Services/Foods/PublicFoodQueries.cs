using System.Linq;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Data;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// The single definition of "publicly visible" used by every public query:
    /// status Published, category active, and a VERIFIED profile flagged primary.
    /// </summary>
    internal static class PublicFoodQueries
    {
        public static IQueryable<Food> PublicFoods(FitLife360DbContext db)
        {
            return OnlyPublic(db.Foods.AsNoTracking());
        }

        public static IQueryable<Food> OnlyPublic(IQueryable<Food> foods)
        {
            return foods.Where(f =>
                f.Status == FoodStatus.Published &&
                f.FoodCategory.IsActive &&
                f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified));
        }
    }
}
