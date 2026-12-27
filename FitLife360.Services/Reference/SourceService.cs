using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Reference
{
    /// <summary>
    /// Citable sources. Admins and Food Editors add/edit (editors need to cite what they enter);
    /// only Admins deactivate or delete, and a source that is cited anywhere can never be deleted.
    /// </summary>
    public class SourceService : ServiceBase, ISourceService
    {
        public SourceService(FitLife360DbContext db)
            : base(db)
        {
        }

        public async Task<IReadOnlyList<Source>> ListAsync(bool includeInactive)
        {
            return await Db.Sources.AsNoTracking()
                .Where(s => includeInactive || s.IsActive)
                .OrderBy(s => s.Priority).ThenBy(s => s.ShortName)
                .ToListAsync();
        }

        public async Task<PagedResult<SourceListItem>> SearchAsync(SourceListCriteria criteria)
        {
            criteria = criteria ?? new SourceListCriteria();
            var page = criteria.Page < 1 ? 1 : criteria.Page;
            var pageSize = criteria.PageSize < 1 ? 20 : Math.Min(criteria.PageSize, 100);

            IQueryable<Source> query = Db.Sources.AsNoTracking();
            var text = TextNormalizer.Clean(criteria.Query);
            if (text != null)
            {
                query = query.Where(s => s.ShortName.Contains(text) || s.Title.Contains(text) ||
                                         s.Organization.Contains(text) || s.Authors.Contains(text));
            }

            if (criteria.Type.HasValue)
            {
                var type = criteria.Type.Value;
                query = query.Where(s => s.SourceType == type);
            }

            if (criteria.Status == ActiveFilter.Active)
            {
                query = query.Where(s => s.IsActive);
            }
            else if (criteria.Status == ActiveFilter.Inactive)
            {
                query = query.Where(s => !s.IsActive);
            }

            var total = await query.CountAsync();
            var items = await query
                .OrderBy(s => s.Priority).ThenBy(s => s.ShortName)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(s => new SourceListItem
                {
                    Id = s.Id,
                    ShortName = s.ShortName,
                    Title = s.Title,
                    Organization = s.Organization,
                    SourceType = s.SourceType,
                    PublicationYear = s.PublicationYear,
                    Priority = s.Priority,
                    IsActive = s.IsActive,
                    Usage = new SourceUsage
                    {
                        ProfileCount = Db.NutritionProfiles.Count(p => p.SourceId == s.Id),
                        HealthNoteCount = Db.FoodHealthNotes.Count(n => n.SourceId == s.Id),
                        ReferenceCount = Db.FoodReferences.Count(r => r.SourceId == s.Id)
                    }
                })
                .ToListAsync();

            return new PagedResult<SourceListItem> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
        }

        public async Task<SourceDetails> GetDetailsAsync(int sourceId)
        {
            var source = await Db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sourceId);
            if (source == null)
            {
                return null;
            }

            return new SourceDetails
            {
                Source = source,
                Usage = new SourceUsage
                {
                    ProfileCount = await Db.NutritionProfiles.CountAsync(p => p.SourceId == sourceId),
                    HealthNoteCount = await Db.FoodHealthNotes.CountAsync(n => n.SourceId == sourceId),
                    ReferenceCount = await Db.FoodReferences.CountAsync(r => r.SourceId == sourceId)
                }
            };
        }

        public async Task<OperationResult<int>> CreateAsync(SourceInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var errors = Validate(input);
            var shortName = TextNormalizer.Clean(input?.ShortName);
            if (shortName != null && await Db.Sources.AnyAsync(s => s.ShortName == shortName))
            {
                errors.Add("A source with this short name already exists.");
            }

            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var source = new Source();
            Apply(source, input);
            Db.Sources.Add(source);
            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(source.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int sourceId, SourceInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var source = await Db.Sources.SingleOrDefaultAsync(s => s.Id == sourceId);
            if (source == null)
            {
                return OperationResult.NotFound("Source not found.");
            }

            var errors = Validate(input);
            var shortName = TextNormalizer.Clean(input?.ShortName);
            if (shortName != null && await Db.Sources.AnyAsync(s => s.ShortName == shortName && s.Id != sourceId))
            {
                errors.Add("A source with this short name already exists.");
            }

            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            Apply(source, input);
            return await SaveAsync();
        }

        public async Task<OperationResult> SetActiveAsync(int sourceId, bool isActive, Actor actor)
        {
            var auth = RequireAdmin(actor, "activate or deactivate sources");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var source = await Db.Sources.SingleOrDefaultAsync(s => s.Id == sourceId);
            if (source == null)
            {
                return OperationResult.NotFound("Source not found.");
            }

            source.IsActive = isActive;
            return await SaveAsync();
        }

        public async Task<OperationResult> DeleteAsync(int sourceId, Actor actor)
        {
            var auth = RequireAdmin(actor, "delete sources");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var source = await Db.Sources.SingleOrDefaultAsync(s => s.Id == sourceId);
            if (source == null)
            {
                return OperationResult.NotFound("Source not found.");
            }

            var usage = (await GetDetailsAsync(sourceId)).Usage;
            if (usage.IsInUse)
            {
                return OperationResult.Conflict("This source is cited by foods and cannot be deleted. Deactivate it instead.");
            }

            Db.Sources.Remove(source);
            return await SaveAsync();
        }

        private static void Apply(Source source, SourceInput input)
        {
            source.ShortName = TextNormalizer.Clean(input.ShortName);
            source.Title = TextNormalizer.Clean(input.Title);
            source.Authors = TextNormalizer.Clean(input.Authors);
            source.Organization = TextNormalizer.Clean(input.Organization);
            source.SourceType = input.SourceType;
            source.Edition = TextNormalizer.Clean(input.Edition);
            source.PublicationYear = input.PublicationYear;
            source.Url = TextNormalizer.Clean(input.Url);
            source.Doi = TextNormalizer.Clean(input.Doi);
            source.AccessedOnUtc = input.AccessedOnUtc;
            source.Priority = input.Priority;
            source.Notes = TextNormalizer.Clean(input.Notes);
        }

        private static List<string> Validate(SourceInput input)
        {
            var errors = new List<string>();
            if (input == null)
            {
                errors.Add("Source details are required.");
                return errors;
            }

            Require(errors, input.ShortName, "Short name", 50, true);
            Require(errors, input.Title, "Title", 300, true);
            Require(errors, input.Authors, "Authors", 500, false);
            Require(errors, input.Organization, "Organization", 300, false);
            Require(errors, input.Edition, "Edition", 100, false);
            Require(errors, input.Doi, "DOI", 200, false);
            Require(errors, input.Notes, "Notes", 2000, false);
            Require(errors, input.Url, "URL", 500, false);

            var url = TextNormalizer.Clean(input.Url);
            if (url != null && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
            {
                errors.Add("URL must be a full http(s) address.");
            }

            if (!Enum.IsDefined(typeof(SourceType), input.SourceType))
            {
                errors.Add("Choose a valid source type.");
            }

            if (input.PublicationYear.HasValue && (input.PublicationYear < 1800 || input.PublicationYear > DateTime.UtcNow.Year + 1))
            {
                errors.Add("Publication year is not valid.");
            }

            if (input.Priority < 1 || input.Priority > 100)
            {
                errors.Add("Priority must be between 1 (highest) and 100.");
            }

            return errors;
        }

        private static void Require(List<string> errors, string value, string label, int max, bool required)
        {
            var clean = TextNormalizer.Clean(value);
            if (clean == null)
            {
                if (required)
                {
                    errors.Add(label + " is required.");
                }
            }
            else if (clean.Length > max)
            {
                errors.Add(label + " can be at most " + max + " characters.");
            }
        }
    }
}
