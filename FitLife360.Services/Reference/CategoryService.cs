using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;

namespace FitLife360.Services.Reference
{
    /// <summary>
    /// Food categories (Admin only). Slug and image folder are fixed after creation, because
    /// public URLs and stored image paths depend on them. Categories are deactivated, never deleted.
    /// </summary>
    public class CategoryService : ServiceBase, ICategoryService
    {
        public CategoryService(FitLife360DbContext db)
            : base(db)
        {
        }

        public async Task<IReadOnlyList<FoodCategory>> ListAsync(bool includeInactive)
        {
            return await Db.FoodCategories.AsNoTracking().Include(c => c.Translations)
                .Where(c => includeInactive || c.IsActive)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
                .ToListAsync();
        }

        public async Task<PagedResult<CategoryListItem>> SearchAsync(CategoryListCriteria criteria)
        {
            criteria = criteria ?? new CategoryListCriteria();
            var page = criteria.Page < 1 ? 1 : criteria.Page;
            var pageSize = criteria.PageSize < 1 ? 25 : Math.Min(criteria.PageSize, 100);

            IQueryable<FoodCategory> query = Db.FoodCategories.AsNoTracking();
            var text = TextNormalizer.Clean(criteria.Query);
            if (text != null)
            {
                query = query.Where(c => c.Name.Contains(text) || c.Slug.Contains(text) || c.ImageFolder.Contains(text) ||
                                         c.Translations.Any(t => t.Name.Contains(text)));
            }

            if (criteria.Status == ActiveFilter.Active)
            {
                query = query.Where(c => c.IsActive);
            }
            else if (criteria.Status == ActiveFilter.Inactive)
            {
                query = query.Where(c => !c.IsActive);
            }

            var total = await query.CountAsync();
            var rows = await query
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    c.Slug,
                    c.ImageFolder,
                    c.SortOrder,
                    c.IsActive,
                    FoodCount = c.Foods.Count(),
                    PublishedFoodCount = c.Foods.Count(f => f.Status == FoodStatus.Published),
                    Translations = c.Translations.Select(t => new { t.LanguageId, t.Name })
                })
                .ToListAsync();

            var languages = await TranslatableLanguagesAsync();
            var items = rows.Select(r => new CategoryListItem
            {
                Id = r.Id,
                Name = r.Name,
                Slug = r.Slug,
                ImageFolder = r.ImageFolder,
                SortOrder = r.SortOrder,
                IsActive = r.IsActive,
                FoodCount = r.FoodCount,
                PublishedFoodCount = r.PublishedFoodCount,
                Translations = languages.Select(l => Status(l, r.Translations.Where(t => t.LanguageId == l.Id).Select(t => t.Name).FirstOrDefault())).ToList()
            }).ToList();

            return new PagedResult<CategoryListItem> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
        }

        public async Task<CategoryDetails> GetDetailsAsync(int categoryId)
        {
            var category = await Db.FoodCategories.AsNoTracking().Include(c => c.Translations).SingleOrDefaultAsync(c => c.Id == categoryId);
            if (category == null)
            {
                return null;
            }

            var languages = await TranslatableLanguagesAsync();
            return new CategoryDetails
            {
                Category = category,
                FoodCount = await Db.Foods.CountAsync(f => f.FoodCategoryId == categoryId),
                PublishedFoodCount = await Db.Foods.CountAsync(f => f.FoodCategoryId == categoryId && f.Status == FoodStatus.Published),
                Translations = languages.Select(l => Status(l, category.Translations.Where(t => t.LanguageId == l.Id).Select(t => t.Name).FirstOrDefault())).ToList()
            };
        }

        public async Task<OperationResult> DeleteAsync(int categoryId, Actor actor)
        {
            var auth = RequireAdmin(actor, "delete categories");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var category = await Db.FoodCategories.Include(c => c.Translations).SingleOrDefaultAsync(c => c.Id == categoryId);
            if (category == null)
            {
                return OperationResult.NotFound("Category not found.");
            }

            // Any food (draft, published or archived) means images, history and audit records depend
            // on this category: it can only be deactivated.
            if (await Db.Foods.AnyAsync(f => f.FoodCategoryId == categoryId))
            {
                return OperationResult.Conflict("This category is used by foods and cannot be deleted. Deactivate it instead.");
            }

            Db.FoodCategoryTranslations.RemoveRange(category.Translations.ToList());
            Db.FoodCategories.Remove(category);
            return await SaveAsync();
        }

        private async Task<List<Language>> TranslatableLanguagesAsync()
        {
            return await Db.Languages.AsNoTracking()
                .Where(l => l.IsActive && l.Code != Language.EnglishCode)
                .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
                .ToListAsync();
        }

        private static TranslationStatus Status(Language language, string name)
        {
            return new TranslationStatus
            {
                LanguageId = language.Id,
                LanguageCode = language.Code,
                LanguageName = language.Name,
                NativeName = language.NativeName,
                Name = name
            };
        }

        public async Task<OperationResult<int>> CreateAsync(CategoryInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage categories");
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = Validate(name, input?.Description);
            var slug = SlugGenerator.Generate(TextNormalizer.Clean(input?.Slug) ?? name ?? string.Empty);
            var folder = SlugGenerator.Generate(TextNormalizer.Clean(input?.ImageFolder) ?? slug);
            if (slug.Length > 120 || folder.Length > 50)
            {
                errors.Add("Slug (max 120) or image folder (max 50) is too long.");
            }

            if (name != null && await Db.FoodCategories.AnyAsync(c => c.Name == name))
            {
                errors.Add("A category with this name already exists.");
            }

            if (await Db.FoodCategories.AnyAsync(c => c.Slug == slug))
            {
                errors.Add("A category with this slug already exists.");
            }

            if (await Db.FoodCategories.AnyAsync(c => c.ImageFolder == folder))
            {
                errors.Add("Another category already uses this image folder.");
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var category = new FoodCategory
            {
                Name = name,
                Slug = slug,
                ImageFolder = folder,
                Description = TextNormalizer.Clean(input.Description),
                SortOrder = input.SortOrder
            };
            Db.FoodCategories.Add(category);
            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(category.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int categoryId, CategoryInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage categories");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var category = await Db.FoodCategories.SingleOrDefaultAsync(c => c.Id == categoryId);
            if (category == null)
            {
                return OperationResult.NotFound("Category not found.");
            }

            var name = TextNormalizer.Clean(input?.Name);
            var errors = Validate(name, input?.Description);
            if (name != null && await Db.FoodCategories.AnyAsync(c => c.Name == name && c.Id != categoryId))
            {
                errors.Add("A category with this name already exists.");
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            category.Name = name;
            category.Description = TextNormalizer.Clean(input.Description);
            category.SortOrder = input.SortOrder;
            return await SaveAsync();
        }

        public async Task<OperationResult> SetActiveAsync(int categoryId, bool isActive, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage categories");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var category = await Db.FoodCategories.SingleOrDefaultAsync(c => c.Id == categoryId);
            if (category == null)
            {
                return OperationResult.NotFound("Category not found.");
            }

            category.IsActive = isActive;
            return await SaveAsync();
        }

        public async Task<OperationResult> SetTranslationAsync(int categoryId, int languageId, string name, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage category translations");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var category = await Db.FoodCategories.Include(c => c.Translations).SingleOrDefaultAsync(c => c.Id == categoryId);
            if (category == null)
            {
                return OperationResult.NotFound("Category not found.");
            }

            if (!await Db.Languages.AnyAsync(l => l.Id == languageId && l.IsActive))
            {
                return OperationResult.Invalid("Choose an active language.");
            }

            var clean = TextNormalizer.Clean(name);
            if (clean == null || clean.Length > 100)
            {
                return OperationResult.Invalid("A translated name of up to 100 characters is required.");
            }

            var existing = category.Translations.FirstOrDefault(t => t.LanguageId == languageId);
            if (existing == null)
            {
                category.Translations.Add(new FoodCategoryTranslation { FoodCategory = category, LanguageId = languageId, Name = clean });
            }
            else
            {
                existing.Name = clean;
            }

            return await SaveAsync();
        }

        public async Task<OperationResult> RemoveTranslationAsync(int categoryId, int languageId, Actor actor)
        {
            var auth = RequireAdmin(actor, "manage category translations");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var translation = await Db.FoodCategoryTranslations.SingleOrDefaultAsync(t => t.FoodCategoryId == categoryId && t.LanguageId == languageId);
            if (translation == null)
            {
                return OperationResult.NotFound("Translation not found.");
            }

            Db.FoodCategoryTranslations.Remove(translation);
            return await SaveAsync();
        }

        private static List<string> Validate(string name, string description)
        {
            var errors = new List<string>();
            if (name == null || name.Length > 100)
            {
                errors.Add("A category name of up to 100 characters is required.");
            }

            if ((TextNormalizer.Clean(description) ?? string.Empty).Length > 1000)
            {
                errors.Add("Description can be at most 1000 characters.");
            }

            return errors;
        }
    }
}
