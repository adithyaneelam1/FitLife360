using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Foods
{
    /// <summary>
    /// Public, read-only search and details. Only published foods with a VERIFIED primary profile
    /// are visible; only verified, cited health notes are shown. Nutrient filters only match foods
    /// that actually have that nutrient value — a missing value is never treated as zero.
    /// </summary>
    public class FoodSearchService : IFoodSearchService
    {
        public const string EnergyCode = "ENERGY";
        public const string ProteinCode = "PROTEIN";

        private readonly FitLife360DbContext _db;

        public FoodSearchService(FitLife360DbContext db)
        {
            _db = db;
        }

        public async Task<IReadOnlyList<PublicFoodCategory>> GetPublicCategoriesAsync(string languageCode)
        {
            languageCode = NormalizeLanguageCode(languageCode);
            var categories = await _db.FoodCategories.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.Slug,
                    c.Description,
                    DisplayName = c.Translations
                        .Where(t => t.Language.Code == languageCode && t.Language.IsActive)
                        .Select(t => t.Name).FirstOrDefault()
                })
                .ToListAsync();

            if (categories.Count == 0)
            {
                return new List<PublicFoodCategory>();
            }

            var categoryIds = categories.Select(c => c.Id).ToList();
            var visibleFoods = await PublicFoodQueries.PublicFoods(_db)
                .Where(f => categoryIds.Contains(f.FoodCategoryId))
                .OrderBy(f => f.Name)
                .Select(f => new
                {
                    f.FoodCategoryId,
                    ImagePath = f.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                        .Select(i => i.FilePath).FirstOrDefault()
                })
                .ToListAsync();

            return categories.Select(category =>
            {
                var foods = visibleFoods.Where(f => f.FoodCategoryId == category.Id).ToList();
                return new PublicFoodCategory
                {
                    Id = category.Id,
                    EnglishName = category.Name,
                    Name = string.IsNullOrWhiteSpace(category.DisplayName) ? category.Name : category.DisplayName,
                    Slug = category.Slug,
                    Description = category.Description,
                    FoodCount = foods.Count,
                    ImagePath = foods.Select(f => f.ImagePath).FirstOrDefault(path => !string.IsNullOrWhiteSpace(path))
                };
            }).ToList();
        }

        public async Task<PublicFoodCategory> GetPublicCategoryAsync(string slug, string languageCode)
        {
            var cleanSlug = TextNormalizer.Clean(slug)?.ToLowerInvariant();
            if (cleanSlug == null)
            {
                return null;
            }

            return (await GetPublicCategoriesAsync(languageCode)).SingleOrDefault(c => c.Slug == cleanSlug);
        }

        public async Task<IReadOnlyList<FoodComparisonOption>> GetComparisonOptionsAsync()
        {
            return await PublicFoodQueries.PublicFoods(_db)
                .OrderBy(f => f.Name)
                .Select(f => new FoodComparisonOption { Name = f.Name, Slug = f.Slug })
                .ToListAsync();
        }

        public async Task<IReadOnlyList<FoodNutrition>> GetPublicNutritionAsync()
        {
            return await PublicNutrition(_db.Foods.AsNoTracking()).ToListAsync();
        }

        /// <summary>Leaves out every food that is not public.</summary>
        public static IQueryable<FoodNutrition> PublicNutrition(IQueryable<Food> foods)
        {
            return PublicFoodQueries.OnlyPublic(foods).OrderBy(f => f.Name).Select(f => new FoodNutrition
            {
                Name = f.Name,
                Slug = f.Slug,
                CategoryName = f.FoodCategory.Name,
                CategorySlug = f.FoodCategory.Slug,
                PreparationState = f.NutritionProfiles.Where(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified).Select(p => p.PreparationState).FirstOrDefault(),
                OtherNames = f.Names.Where(n => n.Language.IsActive).Select(n => n.Name),
                Transliterations = f.Names.Where(n => n.Language.IsActive && n.Transliteration != null).Select(n => n.Transliteration),
                Amounts = f.NutritionProfiles.Where(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified)
                    .SelectMany(p => p.Values).Where(v => v.Nutrient.IsActive)
                    .Select(v => new NutrientAmount { Code = v.Nutrient.Code, Name = v.Nutrient.Name, Unit = v.Nutrient.Unit, Group = v.Nutrient.Group, IsCore = v.Nutrient.IsCore, Amount = v.Amount })
            });
        }

        private static string NormalizeLanguageCode(string languageCode)
        {
            var code = TextNormalizer.Clean(languageCode)?.ToLowerInvariant();
            return code == Language.TeluguCode || code == Language.HindiCode || code == Language.EnglishCode
                ? code
                : Language.EnglishCode;
        }

        public async Task<FoodSearchResult> SearchAsync(FoodSearchCriteria input)
        {
            var criteria = FoodSearchRules.Normalize(input);
            var ids = await NutrientIdsAsync();
            var energyId = ids.EnergyId;
            var proteinId = ids.ProteinId;
            var teluguId = await LanguageIdAsync(Language.TeluguCode);
            var hindiId = await LanguageIdAsync(Language.HindiCode);

            var query = PublicFoodQueries.PublicFoods(_db);

            string folded = null;
            if (criteria.Query != null)
            {
                var text = criteria.Query;
                folded = TextNormalizer.FoldForSearch(text);
                query = query.Where(f =>
                    f.Name.Contains(text) ||
                    f.ScientificName.Contains(text) ||
                    f.Names.Any(n => n.Name.Contains(text) || n.Transliteration.Contains(folded)));
            }

            if (criteria.CategorySlug != null)
            {
                var slug = criteria.CategorySlug;
                query = query.Where(f => f.FoodCategory.Slug == slug);
            }

            // Nutrient filters: the food must HAVE the value in its verified primary profile.
            if (criteria.MinCalories.HasValue || criteria.MaxCalories.HasValue)
            {
                var min = criteria.MinCalories;
                var max = criteria.MaxCalories;
                query = query.Where(f => f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified &&
                    p.Values.Any(v => v.NutrientId == energyId && (min == null || v.Amount >= min) && (max == null || v.Amount <= max))));
            }

            if (criteria.MinProtein.HasValue || criteria.MaxProtein.HasValue)
            {
                var min = criteria.MinProtein;
                var max = criteria.MaxProtein;
                query = query.Where(f => f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified &&
                    p.Values.Any(v => v.NutrientId == proteinId && (min == null || v.Amount >= min) && (max == null || v.Amount <= max))));
            }

            var projected = query.Select(f => new FoodSearchItem
            {
                Id = f.Id,
                Name = f.Name,
                Slug = f.Slug,
                CategoryName = f.FoodCategory.Name,
                CategorySlug = f.FoodCategory.Slug,
                TeluguName = f.Names.Where(n => n.LanguageId == teluguId).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                HindiName = f.Names.Where(n => n.LanguageId == hindiId).OrderByDescending(n => n.IsPrimary).Select(n => n.Name).FirstOrDefault(),
                ImagePath = f.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.FilePath).FirstOrDefault(),
                ImageAltText = f.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.AltText).FirstOrDefault(),
                Calories = f.NutritionProfiles.Where(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified)
                    .SelectMany(p => p.Values).Where(v => v.NutrientId == energyId).Select(v => (decimal?)v.Amount).FirstOrDefault(),
                Protein = f.NutritionProfiles.Where(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified)
                    .SelectMany(p => p.Values).Where(v => v.NutrientId == proteinId).Select(v => (decimal?)v.Amount).FirstOrDefault()
            });

            IOrderedQueryable<FoodSearchItem> ordered;
            switch (criteria.Sort)
            {
                case FoodSearchSort.ProteinDescending:
                    // Foods without a protein value go last; they are never ranked as zero.
                    ordered = projected.OrderBy(i => i.Protein == null).ThenByDescending(i => i.Protein).ThenBy(i => i.Name);
                    break;
                case FoodSearchSort.CaloriesAscending:
                    ordered = projected.OrderBy(i => i.Calories == null).ThenBy(i => i.Calories).ThenBy(i => i.Name);
                    break;
                default:
                    ordered = projected.OrderBy(i => i.Name);
                    break;
            }

            var total = await query.CountAsync();
            var items = await ordered.Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize).ToListAsync();

            if (criteria.Query != null && items.Count > 0)
            {
                await AnnotateMatchesAsync(items, criteria.Query, folded);
            }

            return new FoodSearchResult { Criteria = criteria, Items = items, TotalCount = total };
        }

        public async Task<FoodDetails> GetPublicDetailsAsync(string slug)
        {
            var cleanSlug = TextNormalizer.Clean(slug)?.ToLowerInvariant();
            if (cleanSlug == null)
            {
                return null;
            }

            var food = await PublicFoodQueries.PublicFoods(_db)
                .Where(f => f.Slug == cleanSlug)
                .Select(f => new { f.Id, f.Name, f.Slug, f.ScientificName, f.Description, Category = f.FoodCategory.Name, CategorySlug = f.FoodCategory.Slug })
                .SingleOrDefaultAsync();
            if (food == null)
            {
                return null;
            }

            var names = await _db.FoodNames.AsNoTracking().Where(n => n.FoodId == food.Id && n.Language.IsActive)
                .OrderBy(n => n.Language.SortOrder).ThenByDescending(n => n.IsPrimary).ThenBy(n => n.Name)
                .Select(n => new FoodNameItem
                {
                    LanguageCode = n.Language.Code,
                    LanguageName = n.Language.Name,
                    NativeLanguageName = n.Language.NativeName,
                    Name = n.Name,
                    Transliteration = n.Transliteration,
                    IsPrimary = n.IsPrimary
                }).ToListAsync();

            var varieties = await _db.FoodVarieties.AsNoTracking().Where(v => v.FoodId == food.Id)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Name)
                .Select(v => new FoodVarietyItem { Name = v.Name, Description = v.Description }).ToListAsync();

            var images = await _db.FoodImages.AsNoTracking().Where(i => i.FoodId == food.Id)
                .OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                .Select(i => new FoodImageItem { FilePath = i.FilePath, AltText = i.AltText, Credit = i.Credit, License = i.License, SourceUrl = i.SourceUrl, IsPrimary = i.IsPrimary })
                .ToListAsync();

            var profile = await _db.NutritionProfiles.AsNoTracking()
                .Include(p => p.Values).Include(p => p.Source).Include(p => p.FoodVariety)
                .SingleAsync(p => p.FoodId == food.Id && p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified);

            var notes = await _db.FoodHealthNotes.AsNoTracking()
                .Where(n => n.FoodId == food.Id && n.VerificationStatus == VerificationStatus.Verified && n.SourceId != null && n.Language.IsActive)
                .OrderBy(n => n.SortOrder).ThenBy(n => n.Id)
                .Select(n => new { n.NoteType, n.Title, n.Body, n.SourceDetail, SourceId = n.SourceId.Value })
                .ToListAsync();

            var foodReferences = await _db.FoodReferences.AsNoTracking().Where(r => r.FoodId == food.Id)
                .OrderBy(r => r.SortOrder).Select(r => new { r.SourceId, r.Note }).ToListAsync();

            // Number references: nutrition source first, then sources cited by notes, then the reading list.
            var orderedSourceIds = new List<int> { profile.SourceId };
            orderedSourceIds.AddRange(notes.Select(n => n.SourceId));
            orderedSourceIds.AddRange(foodReferences.Select(r => r.SourceId));
            orderedSourceIds = orderedSourceIds.Distinct().ToList();

            var sources = await _db.Sources.AsNoTracking().Where(s => orderedSourceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
            var referenceNotes = foodReferences.GroupBy(r => r.SourceId).ToDictionary(g => g.Key, g => g.First().Note);
            var references = orderedSourceIds.Select((id, index) =>
            {
                var s = sources[id];
                referenceNotes.TryGetValue(id, out var note);
                return new ReferenceItem
                {
                    Number = index + 1,
                    SourceId = s.Id,
                    ShortName = s.ShortName,
                    Title = s.Title,
                    Authors = s.Authors,
                    Organization = s.Organization,
                    PublicationYear = s.PublicationYear,
                    Edition = s.Edition,
                    Url = s.Url,
                    Doi = s.Doi,
                    Note = note
                };
            }).ToList();
            var numberOf = references.ToDictionary(r => r.SourceId, r => r.Number);

            var nutrients = await _db.Nutrients.AsNoTracking().Where(n => n.IsActive).OrderBy(n => n.SortOrder).ToListAsync();
            var amounts = profile.Values.ToDictionary(v => v.NutrientId, v => v.Amount);

            return new FoodDetails
            {
                Id = food.Id,
                Name = food.Name,
                Slug = food.Slug,
                ScientificName = food.ScientificName,
                Description = food.Description,
                CategoryName = food.Category,
                CategorySlug = food.CategorySlug,
                Names = names,
                Varieties = varieties,
                Images = images,
                Nutrition = new NutritionPanel
                {
                    BasisGrams = NutritionProfile.BasisGrams,
                    PreparationState = profile.PreparationState,
                    VarietyName = profile.FoodVariety?.Name,
                    SourceShortName = profile.Source.ShortName,
                    SourceTitle = profile.Source.Title,
                    SourceReference = profile.SourceReference,
                    SourceReferenceNumber = numberOf[profile.SourceId],
                    VerifiedAtUtc = profile.VerifiedAtUtc,
                    Nutrients = nutrients.Select(n => new NutrientAmount
                    {
                        Code = n.Code,
                        Name = n.Name,
                        Unit = n.Unit,
                        Group = n.Group,
                        IsCore = n.IsCore,
                        Amount = amounts.TryGetValue(n.Id, out var amount) ? amount : (decimal?)null
                    }).ToList()
                },
                Benefits = notes.Where(n => n.NoteType == HealthNoteType.Benefit)
                    .Select(n => new HealthNoteItem { Title = n.Title, Body = n.Body, SourceDetail = n.SourceDetail, ReferenceNumber = numberOf[n.SourceId] }).ToList(),
                Precautions = notes.Where(n => n.NoteType == HealthNoteType.Precaution)
                    .Select(n => new HealthNoteItem { Title = n.Title, Body = n.Body, SourceDetail = n.SourceDetail, ReferenceNumber = numberOf[n.SourceId] }).ToList(),
                ProteinInformation = notes.Where(n => n.NoteType == HealthNoteType.ProteinInformation)
                    .Select(n => new HealthNoteItem { Title = n.Title, Body = n.Body, SourceDetail = n.SourceDetail, ReferenceNumber = numberOf[n.SourceId] }).ToList(),
                References = references
            };
        }

        // ---------------------------------------------------------------------

        internal async Task<(int EnergyId, int ProteinId)> NutrientIdsAsync()
        {
            var ids = await _db.Nutrients.AsNoTracking().Where(n => n.Code == EnergyCode || n.Code == ProteinCode)
                .ToDictionaryAsync(n => n.Code, n => n.Id);
            return (ids[EnergyCode], ids[ProteinCode]);
        }

        private Task<int> LanguageIdAsync(string code)
        {
            return _db.Languages.Where(l => l.Code == code).Select(l => l.Id).SingleAsync();
        }

        private async Task AnnotateMatchesAsync(List<FoodSearchItem> items, string text, string folded)
        {
            var ids = items.Select(i => i.Id).ToList();
            var names = await _db.FoodNames.AsNoTracking().Where(n => ids.Contains(n.FoodId))
                .Select(n => new { n.FoodId, n.Name, n.Transliteration, Language = n.Language.Name, IsEnglish = n.Language.Code == Language.EnglishCode })
                .ToListAsync();

            foreach (var item in items)
            {
                if (item.Name.IndexOf(text, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    item.MatchedOn = "English name";
                    continue;
                }

                var own = names.Where(n => n.FoodId == item.Id).ToList();
                var byName = own.FirstOrDefault(n => !n.IsEnglish && n.Name.IndexOf(text, System.StringComparison.OrdinalIgnoreCase) >= 0);
                if (byName != null)
                {
                    item.MatchedOn = byName.Language + " name";
                    continue;
                }

                var byTransliteration = own.FirstOrDefault(n => n.Transliteration != null && folded != null && n.Transliteration.Contains(folded));
                item.MatchedOn = byTransliteration != null
                    ? byTransliteration.Language + " transliteration"
                    : "Scientific name";
            }
        }
    }
}
