using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.Validation;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Data;

namespace FitLife360.Services.Common
{
    public abstract class ServiceBase
    {
        public const string ConcurrencyMessage =
            "Someone else changed this item after you opened it. Reload the page to see the latest version, then try again.";

        protected ServiceBase(FitLife360DbContext db)
        {
            Db = db ?? throw new ArgumentNullException(nameof(db));
        }

        protected FitLife360DbContext Db { get; }

        protected static OperationResult RequireContentEditor(Actor actor)
        {
            return actor != null && actor.CanEditFoodContent
                ? OperationResult.Success()
                : OperationResult.Forbidden("Only Admins and Food Editors can change food information.");
        }

        protected static OperationResult RequireAdmin(Actor actor, string what)
        {
            return actor != null && actor.IsAdmin
                ? OperationResult.Success()
                : OperationResult.Forbidden("Only Admins can " + what + ".");
        }

        /// <summary>Foods can be changed unless missing or archived.</summary>
        protected static OperationResult CheckEditable(Food food)
        {
            if (food == null)
            {
                return OperationResult.NotFound("Food not found.");
            }

            return food.Status == FoodStatus.Archived
                ? OperationResult.Conflict("Archived foods cannot be edited. Restore the food first.")
                : OperationResult.Success();
        }

        /// <summary>Adds an audit record (saved with the next SaveChanges).</summary>
        protected void Audit(Food food, FoodAuditAction action, Actor actor, string details)
        {
            Db.FoodAuditLog.Add(new FoodAuditEntry
            {
                Food = food,
                FoodId = food.Id,
                Action = action,
                UserId = actor.UserId,
                UserDisplayName = TextNormalizer.Truncate(actor.DisplayName, 150),
                OccurredAtUtc = DateTime.UtcNow,
                Details = TextNormalizer.Truncate(details, 1000)
            });
        }

        /// <summary>Marks the food as changed by the actor (also bumps its row version).</summary>
        protected static void Touch(Food food, Actor actor)
        {
            food.UpdatedByUserId = actor.UserId;
            food.UpdatedAtUtc = DateTime.UtcNow;
        }

        /// <summary>
        /// Optimistic concurrency: the save fails with a conflict if the row changed since the
        /// caller loaded it (rowVersion as rendered in the edit form). Null = no check requested.
        /// </summary>
        protected void ExpectRowVersion(object entity, byte[] expected)
        {
            if (expected != null && expected.Length > 0)
            {
                Db.Entry(entity).Property("RowVersion").OriginalValue = expected;
            }
        }

        /// <summary>Saves, translating concurrency and validation failures into results.</summary>
        protected async Task<OperationResult> SaveAsync()
        {
            try
            {
                await Db.SaveChangesAsync();
                return OperationResult.Success();
            }
            catch (DbUpdateConcurrencyException)
            {
                return OperationResult.Conflict(ConcurrencyMessage);
            }
            catch (DbEntityValidationException ex)
            {
                return OperationResult.Invalid(ex.EntityValidationErrors.SelectMany(e => e.ValidationErrors).Select(e => e.ErrorMessage));
            }
        }

        protected Task<int> LanguageIdAsync(string code)
        {
            return Db.Languages.Where(l => l.Code == code).Select(l => l.Id).SingleAsync();
        }
    }
}
