using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// Side-by-side comparison of two PUBLIC foods (published + verified primary profile).
    /// Missing values are shown as missing and never declared lower or higher.
    /// </summary>
    public class FoodComparisonService : IFoodComparisonService
    {
        private readonly FitLife360DbContext _db;

        public FoodComparisonService(FitLife360DbContext db)
        {
            _db = db;
        }

        public async Task<OperationResult<FoodComparison>> CompareAsync(string firstSlug, string secondSlug)
        {
            var a = TextNormalizer.Clean(firstSlug)?.ToLowerInvariant();
            var b = TextNormalizer.Clean(secondSlug)?.ToLowerInvariant();
            if (a == null || b == null)
            {
                return OperationResult<FoodComparison>.Invalid("Choose two foods to compare.");
            }

            if (a == b)
            {
                return OperationResult<FoodComparison>.Invalid("Choose two different foods to compare.");
            }

            var first = await LoadSideAsync(a);
            var second = await LoadSideAsync(b);
            if (first == null || second == null)
            {
                return OperationResult<FoodComparison>.NotFound("One of the foods is not available for comparison.");
            }

            var nutrients = await _db.Nutrients.AsNoTracking().Where(n => n.IsActive).OrderBy(n => n.SortOrder).ToListAsync();
            var rows = nutrients.Select(n =>
            {
                var x = first.Values.TryGetValue(n.Id, out var va) ? va : (decimal?)null;
                var y = second.Values.TryGetValue(n.Id, out var vb) ? vb : (decimal?)null;
                return new ComparisonRow
                {
                    Code = n.Code,
                    Name = n.Name,
                    Unit = n.Unit,
                    Group = n.Group,
                    First = x,
                    Second = y,
                    Higher = FoodSearchRules.Higher(x, y)
                };
            }).ToList();

            return OperationResult<FoodComparison>.Success(new FoodComparison
            {
                First = first.Side,
                Second = second.Side,
                SourcesDiffer = first.SourceId != second.SourceId,
                Rows = rows
            });
        }

        private sealed class LoadedSide
        {
            public FoodComparisonSide Side { get; set; }

            public int SourceId { get; set; }

            public Dictionary<int, decimal> Values { get; set; }
        }

        private async Task<LoadedSide> LoadSideAsync(string slug)
        {
            var food = await PublicFoodQueries.PublicFoods(_db)
                .Where(f => f.Slug == slug)
                .Select(f => new
                {
                    f.Name,
                    f.Slug,
                    Telugu = f.Names.Where(n => n.Language.Code == Language.TeluguCode).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                    Hindi = f.Names.Where(n => n.Language.Code == Language.HindiCode).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                    Image = f.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.FilePath).FirstOrDefault(),
                    Profile = f.NutritionProfiles
                        .Where(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified)
                        .Select(p => new
                        {
                            p.SourceId,
                            SourceShortName = p.Source.ShortName,
                            p.SourceReference,
                            p.PreparationState,
                            Values = p.Values.Select(v => new { v.NutrientId, v.Amount })
                        })
                        .FirstOrDefault()
                })
                .SingleOrDefaultAsync();

            if (food == null || food.Profile == null)
            {
                return null;
            }

            return new LoadedSide
            {
                SourceId = food.Profile.SourceId,
                Values = food.Profile.Values.ToDictionary(v => v.NutrientId, v => v.Amount),
                Side = new FoodComparisonSide
                {
                    Name = food.Name,
                    Slug = food.Slug,
                    TeluguName = food.Telugu,
                    HindiName = food.Hindi,
                    ImagePath = food.Image,
                    SourceShortName = food.Profile.SourceShortName,
                    SourceReference = food.Profile.SourceReference,
                    PreparationState = food.Profile.PreparationState
                }
            };
        }
    }
}
