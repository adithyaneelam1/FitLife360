using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Core.Common;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using FitLife360.Services.Nutrition;
using FitLife360.Services.Reference;
using IsolationLevel = System.Transactions.IsolationLevel;

namespace FitLife360.Services.Imports
{
    public sealed class FoodImportResult
    {
        public IList<string> Imported { get; } = new List<string>();

        public IList<string> Skipped { get; } = new List<string>();

        public IList<string> CreatedSources { get; } = new List<string>();
    }

    /// <summary>
    /// Imports the reviewed dataset through the normal food services, so every rule, audit entry and
    /// status applies: foods arrive as Draft, nutrition and health notes as Unverified. Foods that the
    /// preflight blocks (for example because they already exist) are skipped. All or nothing on failure.
    /// </summary>
    public sealed class FoodImportService : ServiceBase
    {
        public FoodImportService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>Read-only preview of what ImportAsync would do.</summary>
        public Task<FoodImportPreflightReport> PreviewAsync(FoodImportDataset dataset)
        {
            return new FoodImportPreflightService(Db).RunAsync(dataset.Foods, dataset.Sources);
        }

        public async Task<OperationResult<FoodImportResult>> ImportAsync(FoodImportDataset dataset, Actor actor)
        {
            var auth = RequireAdmin(actor, "import foods");
            if (!auth.Succeeded)
            {
                return OperationResult<FoodImportResult>.From(auth);
            }

            var preview = await PreviewAsync(dataset);
            if (preview.ReadyCount + preview.WarningCount == 0)
            {
                return OperationResult<FoodImportResult>.Invalid("Nothing was imported: every food is blocked. See the findings for each food.");
            }

            // One open connection for the whole scope: the services save several times each.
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
                    var result = await ImportInTransactionAsync(dataset, preview.NewSources, actor);
                    if (result.Succeeded)
                    {
                        scope.Complete();
                    }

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

        private async Task<OperationResult<FoodImportResult>> ImportInTransactionAsync(FoodImportDataset dataset, IList<string> newSources, Actor actor)
        {
            var result = new FoodImportResult();
            var sources = new SourceService(Db);
            foreach (var shortName in newSources)
            {
                var created = await sources.CreateAsync(dataset.Sources.Single(s => s.ShortName == shortName), actor);
                if (!created.Succeeded)
                {
                    return Failed("source " + shortName, created);
                }

                result.CreatedSources.Add(shortName);
            }

            // Run again now that every source has a real id.
            var report = await PreviewAsync(dataset);
            foreach (var item in report.Foods)
            {
                if (item.Readiness == FoodImportReadiness.Blocked)
                {
                    result.Skipped.Add(item.Name);
                    continue;
                }

                var saved = await SaveFoodAsync(item.Prepared, actor);
                if (!saved.Succeeded)
                {
                    return Failed(item.Name, saved);
                }

                result.Imported.Add(item.Name);
            }

            return OperationResult<FoodImportResult>.Success(result);
        }

        private async Task<OperationResult> SaveFoodAsync(PreparedFoodImport prepared, Actor actor)
        {
            var foods = new FoodService(Db);
            var created = await foods.CreateAsync(prepared.Food, actor);
            if (!created.Succeeded)
            {
                return created;
            }

            var steps = new List<Func<Task<OperationResult>>>();
            steps.AddRange(prepared.Names.Select(n => (Func<Task<OperationResult>>)(async () => await foods.AddNameAsync(created.Value, n, actor))));
            steps.AddRange(prepared.Varieties.Select(v => (Func<Task<OperationResult>>)(async () => await foods.AddVarietyAsync(created.Value, v, actor))));
            steps.Add(async () => await new NutritionProfileService(Db).CreateAsync(created.Value, prepared.Nutrition, actor));
            steps.AddRange(prepared.HealthNotes.Select(n => (Func<Task<OperationResult>>)(async () => await foods.AddHealthNoteAsync(created.Value, n, actor))));
            steps.AddRange(prepared.References.Select(r => (Func<Task<OperationResult>>)(() => foods.AddReferenceAsync(created.Value, r.SourceId, r.Note, actor))));

            foreach (var step in steps)
            {
                var result = await step();
                if (!result.Succeeded)
                {
                    return result;
                }
            }

            return OperationResult.Success();
        }

        private static OperationResult<FoodImportResult> Failed(string what, OperationResult failure)
        {
            return OperationResult<FoodImportResult>.Invalid(
                new[] { "Nothing was imported because " + what + " could not be saved." }.Concat(failure.Errors));
        }
    }
}
