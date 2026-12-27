using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using IsolationLevel = System.Transactions.IsolationLevel;

namespace FitLife360.Services.Fitness
{
    public abstract class FitnessServiceBase : ServiceBase
    {
        public const int PageSize = 12;

        /// <summary>Keeps page x size inside int range for hand-typed page numbers.</summary>
        private const int MaxPage = 100000;

        protected FitnessServiceBase(FitLife360DbContext db)
            : base(db)
        {
        }

        protected static OperationResult RequireSignedIn(Actor actor)
        {
            return actor != null ? OperationResult.Success() : OperationResult.Forbidden("Log in first.");
        }

        /// <summary>Applies the validation attributes of the input class.</summary>
        protected static List<string> Check(object input)
        {
            if (input == null)
            {
                return new List<string> { "The form is empty." };
            }

            var results = new List<ValidationResult>();
            Validator.TryValidateObject(input, new ValidationContext(input), results, true);
            return results.Select(r => r.ErrorMessage).ToList();
        }

        /// <summary>
        /// Every change to an existing record must carry the version it was opened with. A missing,
        /// malformed or old version is a conflict, never a silent overwrite.
        /// </summary>
        protected OperationResult CheckVersion(object entity, byte[] current, string expected)
        {
            byte[] version;
            try
            {
                version = Convert.FromBase64String(expected ?? string.Empty);
            }
            catch (FormatException)
            {
                version = new byte[0];
            }

            if (!version.SequenceEqual(current))
            {
                return OperationResult.Conflict(ConcurrencyMessage);
            }

            ExpectRowVersion(entity, version);
            return OperationResult.Success();
        }

        /// <summary>Also turns a lost race on a unique index into a conflict instead of a server error.</summary>
        protected async Task<OperationResult> SaveChangesAsync()
        {
            try
            {
                return await SaveAsync();
            }
            catch (DbUpdateException ex) when (ex.GetBaseException() is SqlException sql && (sql.Number == 2601 || sql.Number == 2627))
            {
                return OperationResult.Conflict("The same item was just saved by another request. Reload the page and check it.");
            }
        }

        /// <summary>Runs the work in a transaction, one caller at a time per resource name.</summary>
        protected async Task<OperationResult> RunLockedAsync(string resource, Func<Task<OperationResult>> work)
        {
            var connection = Db.Database.Connection;
            var ambient = Transaction.Current;
            using (var scope = new TransactionScope(TransactionScopeOption.Required,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled))
            {
                var opened = connection.State == ConnectionState.Closed;
                if (opened)
                {
                    await connection.OpenAsync();
                }
                else if (ambient == null)
                {
                    connection.EnlistTransaction(Transaction.Current);
                }

                try
                {
                    await Db.Database.ExecuteSqlCommandAsync(TransactionalBehavior.DoNotEnsureTransaction,
                        "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @p0, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @r < 0 THROW 51000, 'Lock timed out.', 1;",
                        resource);
                    var result = await work();
                    scope.Complete(); // a refused change wrote nothing
                    return result;
                }
                finally
                {
                    if (opened)
                    {
                        connection.Close();
                    }
                }
            }
        }

        protected static async Task<string> UniqueSlugAsync(string name, IQueryable<string> existing)
        {
            var baseSlug = SlugGenerator.Generate(name);
            var candidate = baseSlug;
            for (var number = 2; await existing.AnyAsync(s => s == candidate); number++)
            {
                candidate = SlugGenerator.WithSuffix(baseSlug, number);
            }

            return candidate;
        }

        protected static async Task<PagedResult<T>> PageAsync<T>(IOrderedQueryable<T> query, int page, int pageSize = PageSize)
        {
            page = Math.Max(1, Math.Min(page, MaxPage));
            return new PagedResult<T>
            {
                TotalCount = await query.CountAsync(),
                Items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(),
                Page = page,
                PageSize = pageSize
            };
        }

        /// <summary>Trims but keeps line breaks (TextNormalizer.Clean would join the lines).</summary>
        protected static string CleanText(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>Null when the review decision is allowed, otherwise why not.</summary>
        protected static string ReviewError(ListingStatus from, ListingStatus to, string note)
        {
            var allowed = (to == ListingStatus.Approved && from != ListingStatus.Approved) ||
                          (to == ListingStatus.Rejected && from == ListingStatus.Pending) ||
                          (to == ListingStatus.Suspended && from == ListingStatus.Approved);
            if (!allowed)
            {
                return "This listing cannot be changed from " + from + " to " + to + ".";
            }

            if (to != ListingStatus.Approved && note == null)
            {
                return "Give a reason. The person who submitted the listing will see it.";
            }

            return note != null && note.Length > 500 ? "The reason can be at most 500 characters." : null;
        }
    }
}
