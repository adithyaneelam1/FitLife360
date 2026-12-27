using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Services.Imports
{
    public enum FoodImportReadiness
    {
        Ready = 0,
        Warning = 1,
        Blocked = 2
    }

    public enum FoodImportIssueLevel
    {
        Warning = 0,
        Blocked = 1
    }

    public sealed class FoodImportIssue
    {
        public FoodImportIssueLevel Level { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
    }

    public sealed class FoodImportNameDraft
    {
        public string LanguageCode { get; set; }
        public string Name { get; set; }
        public string Transliteration { get; set; }
        public bool EditoriallyReviewed { get; set; }
    }

    public sealed class FoodImportVarietyDraft
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
    }

    public sealed class FoodImportNutritionDraft
    {
        public string SourceShortName { get; set; }
        public string SourceReference { get; set; }
        public string PreparationState { get; set; }
        public string VarietyKey { get; set; }
        public decimal? EnergyKjPer100g { get; set; }
        public IDictionary<string, decimal?> ValuesByNutrientCode { get; set; } = new Dictionary<string, decimal?>();
        public string Notes { get; set; }
    }

    public sealed class FoodImportHealthNoteDraft
    {
        public HealthNoteType NoteType { get; set; }
        public string LanguageCode { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public string SourceShortName { get; set; }
        public string SourceDetail { get; set; }
        public int SortOrder { get; set; }
    }

    public sealed class FoodImportReferenceDraft
    {
        public string SourceShortName { get; set; }
        public string Note { get; set; }
        public int SortOrder { get; set; }
    }

    public sealed class FoodImportFoodDraft
    {
        public string Key { get; set; }
        public string CategoryName { get; set; }
        public string EnglishName { get; set; }
        public string ScientificName { get; set; }
        public string ScientificNameSourceShortName { get; set; }
        public string ScientificNameSourceReference { get; set; }
        public bool ScientificNameSourceVerified { get; set; }
        public string Description { get; set; }
        public IList<FoodImportNameDraft> Names { get; set; } = new List<FoodImportNameDraft>();
        public IList<FoodImportVarietyDraft> Varieties { get; set; } = new List<FoodImportVarietyDraft>();
        public FoodImportNutritionDraft Nutrition { get; set; }
        public IList<FoodImportHealthNoteDraft> HealthNotes { get; set; } = new List<FoodImportHealthNoteDraft>();
        public IList<FoodImportReferenceDraft> References { get; set; } = new List<FoodImportReferenceDraft>();
    }

    /// <summary>Resolved service inputs. This is a preview plan only; it has no save operation.</summary>
    public sealed class PreparedFoodImport
    {
        public string Key { get; set; }
        public FoodInput Food { get; set; }
        public IList<FoodNameInput> Names { get; set; } = new List<FoodNameInput>();
        public IList<FoodVarietyInput> Varieties { get; set; } = new List<FoodVarietyInput>();
        public IDictionary<string, int> VarietyIdsByKey { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public NutritionProfileInput Nutrition { get; set; }
        public string NutritionVarietyKey { get; set; }
        public IList<HealthNoteInput> HealthNotes { get; set; } = new List<HealthNoteInput>();
        public IList<PreparedFoodImportReference> References { get; set; } = new List<PreparedFoodImportReference>();
        public string ProposedSlug { get; set; }
    }

    public sealed class PreparedFoodImportReference
    {
        public int SourceId { get; set; }
        public string Note { get; set; }
        public int SortOrder { get; set; }
    }

    public sealed class FoodImportFoodReport
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string CategoryName { get; set; }
        public int? CategoryId { get; set; }
        public int? NutritionSourceId { get; set; }
        public string ProposedSlug { get; set; }
        public FoodImportReadiness Readiness { get; set; }
        public IList<FoodImportIssue> Issues { get; set; } = new List<FoodImportIssue>();
        public PreparedFoodImport Prepared { get; set; }
    }

    public sealed class FoodImportLookupReport
    {
        public IDictionary<string, int> Categories { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public IDictionary<string, int> Languages { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public IDictionary<string, int> Sources { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public IDictionary<string, int> Nutrients { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int ExistingFoodCount { get; set; }
        public int ExistingFoodNameCount { get; set; }
    }

    public sealed class FoodImportPreflightReport
    {
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public string DatabaseName { get; set; }
        public FoodImportLookupReport Lookups { get; set; } = new FoodImportLookupReport();
        public IList<FoodImportFoodReport> Foods { get; set; } = new List<FoodImportFoodReport>();

        /// <summary>Cited sources that do not exist yet; the import creates them.</summary>
        public IList<string> NewSources { get; set; } = new List<string>();

        public int ReadyCount => Count(FoodImportReadiness.Ready);
        public int WarningCount => Count(FoodImportReadiness.Warning);
        public int BlockedCount => Count(FoodImportReadiness.Blocked);

        private int Count(FoodImportReadiness status)
        {
            var count = 0;
            foreach (var food in Foods)
            {
                if (food.Readiness == status) count++;
            }
            return count;
        }

        public string ToMarkdown()
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine("# Food import preflight");
            text.AppendLine();
            text.AppendLine("- Generated (UTC): " + GeneratedAtUtc.ToString("yyyy-MM-dd HH:mm:ss"));
            text.AppendLine("- Database: " + (DatabaseName ?? "unresolved"));
            text.AppendLine("- Records: " + Foods.Count + " total; " + ReadyCount + " READY, " + WarningCount + " WARNING, " + BlockedCount + " BLOCKED");
            text.AppendLine("- Mode: read-only preview; no records were saved");
            text.AppendLine();
            text.AppendLine("| Food | Category | IFCT reference | Status | Findings |");
            text.AppendLine("|---|---|---|---|---|");
            foreach (var food in Foods)
            {
                var reference = food.Prepared?.Nutrition?.SourceReference ?? "unresolved";
                var findings = food.Issues.Count == 0 ? "None" : string.Join("; ", System.Linq.Enumerable.Select(food.Issues, i => i.Code + ": " + i.Message));
                text.AppendLine("| " + Cell(food.Name) + " | " + Cell(food.CategoryName) + " | " + Cell(reference) + " | **" + food.Readiness.ToString().ToUpperInvariant() + "** | " + Cell(findings) + " |");
            }
            return text.ToString();
        }

        private static string Cell(string value)
        {
            return (value ?? string.Empty).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }
    }
}
