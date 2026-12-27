using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Core.Wellness;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Wellness
{
    /// <summary>Articles, meditations and breathing exercises. Everyone reads published items; only Admins manage them.</summary>
    public class WellnessContentService : FitnessServiceBase
    {
        private const string What = "manage wellness content";

        public WellnessContentService(FitLife360DbContext db)
            : base(db)
        {
        }

        public Task<PagedResult<WellnessContent>> SearchAsync(WellnessCriteria criteria, bool publishedOnly = true)
        {
            var query = Db.WellnessContents.AsNoTracking().Where(c => c.IsPublished || !publishedOnly);
            var text = TextNormalizer.Truncate(TextNormalizer.Clean(criteria.Query), 100);
            if (text != null)
            {
                query = query.Where(c => c.Title.Contains(text) || c.Summary.Contains(text));
            }

            if (criteria.Type.HasValue)
            {
                query = query.Where(c => c.Type == criteria.Type);
            }

            return PageAsync(query.OrderBy(c => c.Title).ThenBy(c => c.Id), criteria.Page);
        }

        /// <summary>Null when the item does not exist or is not published.</summary>
        public Task<WellnessContent> GetPublicAsync(string slug)
        {
            return Db.WellnessContents.AsNoTracking().SingleOrDefaultAsync(c => c.Slug == slug && c.IsPublished);
        }

        public Task<WellnessContent> GetAsync(int id) => Db.WellnessContents.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id);

        public async Task<OperationResult<int>> CreateAsync(WellnessContentInput input, Actor actor)
        {
            var auth = RequireAdmin(actor, What);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var errors = await CheckContentAsync(0, input);
            if (errors.Count > 0)
            {
                return OperationResult<int>.Invalid(errors);
            }

            var content = new WellnessContent
            {
                Type = input.Type.Value,
                CreatedByUserId = actor.UserId,
                Slug = await UniqueSlugAsync(input.Title, Db.WellnessContents.Select(c => c.Slug))
            };
            Apply(content, input, actor);
            Db.WellnessContents.Add(content);
            var saved = await SaveChangesAsync();
            return saved.Succeeded ? OperationResult<int>.Success(content.Id) : OperationResult<int>.From(saved);
        }

        /// <summary>The type is fixed when the item is created.</summary>
        public async Task<OperationResult> UpdateAsync(int id, WellnessContentInput input, Actor actor)
        {
            var found = await FindAsync(id, input?.RowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            input.Type = found.Value.Type;
            var errors = await CheckContentAsync(id, input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            Apply(found.Value, input, actor);
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> SetPublishedAsync(int id, bool published, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            found.Value.IsPublished = published;
            found.Value.UpdatedByUserId = actor.UserId;
            return await SaveChangesAsync();
        }

        public async Task<OperationResult> DeleteAsync(int id, string rowVersion, Actor actor)
        {
            var found = await FindAsync(id, rowVersion, actor);
            if (!found.Succeeded)
            {
                return found;
            }

            if (found.Value.IsPublished)
            {
                return OperationResult.Conflict("Unpublish this item before deleting it.");
            }

            Db.WellnessContents.Remove(found.Value);
            return await SaveChangesAsync();
        }

        private async Task<OperationResult<WellnessContent>> FindAsync(int id, string rowVersion, Actor actor)
        {
            var auth = RequireAdmin(actor, What);
            if (!auth.Succeeded)
            {
                return OperationResult<WellnessContent>.From(auth);
            }

            var content = await Db.WellnessContents.SingleOrDefaultAsync(c => c.Id == id);
            if (content == null)
            {
                return OperationResult<WellnessContent>.NotFound("Item not found.");
            }

            var version = CheckVersion(content, content.RowVersion, rowVersion);
            return version.Succeeded ? OperationResult<WellnessContent>.Success(content) : OperationResult<WellnessContent>.From(version);
        }

        private async Task<List<string>> CheckContentAsync(int id, WellnessContentInput input)
        {
            var errors = Check(input);
            var title = TextNormalizer.Clean(input?.Title);
            if (errors.Count == 0 && await Db.WellnessContents.AnyAsync(c => c.Type == input.Type && c.Title == title && c.Id != id))
            {
                errors.Add("An item of this type with this title already exists.");
            }

            return errors;
        }

        private static void Apply(WellnessContent content, WellnessContentInput input, Actor actor)
        {
            var breathing = content.Type == WellnessContentType.Breathing;
            content.Title = TextNormalizer.Clean(input.Title);
            content.Summary = TextNormalizer.Clean(input.Summary);
            content.Body = CleanText(input.Body);
            content.SafetyNotes = CleanText(input.SafetyNotes);
            content.Sources = CleanText(input.Sources);
            content.MediaUrl = TextNormalizer.Clean(input.MediaUrl);
            content.DurationMinutes = content.Type == WellnessContentType.Meditation ? input.DurationMinutes : null;
            content.InhaleSeconds = breathing ? input.InhaleSeconds : null;
            content.HoldSeconds = breathing ? input.HoldSeconds ?? 0 : (int?)null;
            content.ExhaleSeconds = breathing ? input.ExhaleSeconds : null;
            content.HoldAfterExhaleSeconds = breathing ? input.HoldAfterExhaleSeconds ?? 0 : (int?)null;
            content.Rounds = breathing ? input.Rounds : null;
            content.UpdatedByUserId = actor.UserId;
        }
    }
}
