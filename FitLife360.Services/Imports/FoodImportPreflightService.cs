using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Data;
using FitLife360.Data.Seed;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using FitLife360.Services.Nutrition;

namespace FitLife360.Services.Imports
{
    /// <summary>Read-only database preflight. Every query is no-tracking and this class has no write path.</summary>
    public sealed class FoodImportPreflightService
    {
        private readonly FitLife360DbContext _db;
        public FoodImportPreflightService(FitLife360DbContext db) { _db = db ?? throw new ArgumentNullException(nameof(db)); }

        public async Task<FoodImportPreflightReport> RunAsync(IList<FoodImportFoodDraft> drafts, IList<SourceInput> declaredSources = null)
        {
            if (drafts == null) throw new ArgumentNullException(nameof(drafts));
            var report = new FoodImportPreflightReport { DatabaseName = _db.Database.Connection.Database };
            var categories = await _db.FoodCategories.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.Name, x.Slug }).ToListAsync();
            var languages = await _db.Languages.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.Code }).ToListAsync();
            var sources = await _db.Sources.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.ShortName }).ToListAsync();
            var nutrients = await _db.Nutrients.AsNoTracking().Where(x => x.IsActive).Select(x => new FoodNutrientLookup { Id = x.Id, Code = x.Code, Name = x.Name, Unit = x.Unit }).ToListAsync();
            foreach (var x in categories) { report.Lookups.Categories[x.Name] = x.Id; report.Lookups.Categories[x.Slug] = x.Id; }
            foreach (var x in languages) report.Lookups.Languages[x.Code] = x.Id;
            foreach (var x in sources) report.Lookups.Sources[x.ShortName] = x.Id;
            // Declared sources that do not exist yet are created by the import; an inactive one still blocks.
            var knownSources = new HashSet<string>(await _db.Sources.AsNoTracking().Select(x => x.ShortName).ToListAsync(), StringComparer.OrdinalIgnoreCase);
            foreach (var x in (declaredSources ?? new List<SourceInput>()).Where(x => !knownSources.Contains(x.ShortName))) { report.NewSources.Add(x.ShortName); report.Lookups.Sources[x.ShortName] = 0; }
            foreach (var x in nutrients) report.Lookups.Nutrients[x.Code] = x.Id;

            var foods = await _db.Foods.AsNoTracking().Select(x => new { x.Id, x.Name, x.ScientificName, x.Slug }).ToListAsync();
            var names = await _db.FoodNames.AsNoTracking().Select(x => new { x.FoodId, x.Name, x.Transliteration }).ToListAsync();
            report.Lookups.ExistingFoodCount = foods.Count;
            report.Lookups.ExistingFoodNameCount = names.Count;
            var existingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in foods) { AddKey(existingKeys, f.Name); AddKey(existingKeys, f.ScientificName); AddKey(existingKeys, f.Slug); }
            foreach (var n in names) { AddKey(existingKeys, n.Name); AddKey(existingKeys, n.Transliteration); }

            var incomingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (drafts.Count != 10)
                foreach (var draft in drafts) AddIssue(FindOrCreate(report, draft), FoodImportIssueLevel.Blocked, "SAMPLE_COUNT", "The approved sample must contain exactly 10 foods.");
            foreach (var draft in drafts)
            {
                var item = FindOrCreate(report, draft);
                item.ProposedSlug = SlugGenerator.Generate(draft.EnglishName);
                int id;
                if (!report.Lookups.Categories.TryGetValue(draft.CategoryName ?? string.Empty, out id)) AddIssue(item, FoodImportIssueLevel.Blocked, "CATEGORY", "Active category not found: " + (draft.CategoryName ?? "(blank)")); else { item.CategoryId = id; item.CategoryName = categories.First(x => x.Id == id).Name; }
                if (draft.Nutrition == null) AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRITION", "Nutrition profile draft is missing.");
                else if (!report.Lookups.Sources.TryGetValue(draft.Nutrition.SourceShortName ?? string.Empty, out id)) AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRITION_SOURCE", "Active nutrition source not found: " + (draft.Nutrition.SourceShortName ?? "(blank)")); else item.NutritionSourceId = id;
                if (draft.Nutrition != null)
                {
                    PreparationState prep;
                    if (!Enum.TryParse(draft.Nutrition.PreparationState, true, out prep) || !Enum.IsDefined(typeof(PreparationState), prep)) AddIssue(item, FoodImportIssueLevel.Blocked, "PREPARATION", "Invalid preparation state: " + draft.Nutrition.PreparationState);
                    if (string.IsNullOrWhiteSpace(draft.Nutrition.SourceReference) || draft.Nutrition.SourceReference.Length > 100) AddIssue(item, FoodImportIssueLevel.Blocked, "SOURCE_REFERENCE", "Nutrition source reference is required and must be at most 100 characters.");
                    if ((draft.Nutrition.Notes ?? string.Empty).Length > 1000) AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRITION_NOTES", "Nutrition notes exceed 1000 characters.");
                    ValidateValue(item, report.Lookups, nutrients, "ENERGY", draft.Nutrition.EnergyKjPer100g.HasValue ? FoodImportAdapter.KjToKcal(draft.Nutrition.EnergyKjPer100g.Value) : (decimal?)null);
                    decimal? kcal = null;
                    draft.Nutrition.ValuesByNutrientCode?.TryGetValue("ENERGY", out kcal);
                    if (kcal.HasValue && draft.Nutrition.EnergyKjPer100g.HasValue && Math.Abs(kcal.Value - FoodImportAdapter.KjToKcal(draft.Nutrition.EnergyKjPer100g.Value)) > 0.051m) AddIssue(item, FoodImportIssueLevel.Blocked, "ENERGY_MISMATCH", "Energy in kcal does not match the source value in kJ.");
                    foreach (var value in draft.Nutrition.ValuesByNutrientCode ?? new Dictionary<string, decimal?>())
                        ValidateValue(item, report.Lookups, nutrients, value.Key, value.Value);
                }
                if (draft.Names == null || draft.Names.Count != 2) AddIssue(item, FoodImportIssueLevel.Blocked, "NAMES", "Exactly Telugu and Hindi names are required.");
                foreach (var name in draft.Names ?? new List<FoodImportNameDraft>())
                {
                    if (!report.Lookups.Languages.ContainsKey(name.LanguageCode ?? string.Empty)) AddIssue(item, FoodImportIssueLevel.Blocked, "LANGUAGE", "Active language not found: " + (name.LanguageCode ?? "(blank)"));
                    if (string.IsNullOrWhiteSpace(name.Name) || name.Name.Length > 200 || (name.Transliteration ?? string.Empty).Length > 200) AddIssue(item, FoodImportIssueLevel.Blocked, "NAME_VALIDATION", name.LanguageCode + " name/transliteration is empty or exceeds 200 characters.");
                    if (!name.EditoriallyReviewed) AddIssue(item, FoodImportIssueLevel.Warning, "EDITORIAL_REVIEW", name.LanguageCode + " native-script name and transliteration require editorial review.");
                }
                if (string.IsNullOrWhiteSpace(draft.EnglishName) || draft.EnglishName.Length > 150) AddIssue(item, FoodImportIssueLevel.Blocked, "FOOD_NAME", "English food name is empty or exceeds 150 characters.");
                if ((draft.ScientificName ?? string.Empty).Length > 200 || (draft.Description ?? string.Empty).Length > 4000) AddIssue(item, FoodImportIssueLevel.Blocked, "FOOD_DETAILS", "Scientific name or description exceeds the existing service limit.");
                if (!string.IsNullOrWhiteSpace(draft.ScientificName))
                {
                    if (string.IsNullOrWhiteSpace(draft.ScientificNameSourceShortName) || !report.Lookups.Sources.ContainsKey(draft.ScientificNameSourceShortName)) AddIssue(item, FoodImportIssueLevel.Warning, "SCIENTIFIC_SOURCE", "Scientific-name source is unresolved or inactive.");
                    else if (string.IsNullOrWhiteSpace(draft.ScientificNameSourceReference)) AddIssue(item, FoodImportIssueLevel.Warning, "SCIENTIFIC_SOURCE_DETAIL", "Scientific-name source detail is missing.");
                    if (!draft.ScientificNameSourceVerified) AddIssue(item, FoodImportIssueLevel.Warning, "SCIENTIFIC_REVIEW", "Scientific name needs source/editorial confirmation.");
                }
                if (draft.Varieties != null)
                    foreach (var variety in draft.Varieties)
                        if (string.IsNullOrWhiteSpace(variety.Name) || variety.Name.Length > 150 || (variety.Description ?? string.Empty).Length > 1000) AddIssue(item, FoodImportIssueLevel.Blocked, "VARIETY", "Variety is invalid or exceeds existing service limits.");
                ValidateNotes(item, draft, report.Lookups);
                ValidateReferences(item, draft, report.Lookups);

                var keys = new List<string> { draft.EnglishName, draft.ScientificName, item.ProposedSlug };
                foreach (var name in draft.Names ?? new List<FoodImportNameDraft>()) { keys.Add(name.Name); keys.Add(name.Transliteration); }
                // A food may repeat its own key (a one-word name equals its slug); only other drafts are duplicates.
                foreach (var group in keys.Where(x => !string.IsNullOrWhiteSpace(x)).GroupBy(TextNormalizer.FoldForSearch, StringComparer.OrdinalIgnoreCase))
                {
                    var key = group.Key;
                    var candidate = group.First();
                    if (existingKeys.Contains(key)) AddIssue(item, FoodImportIssueLevel.Blocked, "DUPLICATE_DATABASE", "Existing food/name/alias/scientific-name/slug matches “" + candidate + "”.");
                    if (!incomingKeys.Add(key)) AddIssue(item, FoodImportIssueLevel.Blocked, "DUPLICATE_IMPORT", "Another draft food/name/alias/scientific-name/slug matches “" + candidate + "”.");
                }
                if (draft.Names != null && draft.Names.GroupBy(x => TextNormalizer.FoldForSearch(x.Name)).Any(g => g.Key != null && g.Count() > 1)) AddIssue(item, FoodImportIssueLevel.Blocked, "DUPLICATE_NAME", "Duplicate names within this food draft.");
                item.Prepared = FoodImportAdapter.Prepare(draft, report.Lookups);
                item.Readiness = item.Issues.Any(x => x.Level == FoodImportIssueLevel.Blocked) ? FoodImportReadiness.Blocked : item.Issues.Any() ? FoodImportReadiness.Warning : FoodImportReadiness.Ready;
            }
            return report;
        }

        private static void ValidateValue(FoodImportFoodReport item, FoodImportLookupReport lookups, IList<FoodNutrientLookup> nutrients, string code, decimal? amount)
        {
            if (!amount.HasValue) return; // Missing/below-detection remains absent, never synthesized as zero.
            var nutrient = nutrients.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
            if (nutrient == null || !lookups.Nutrients.ContainsKey(code)) { AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRIENT", "Active nutrient not found: " + code); return; }
            var unit = nutrient.Unit;
            // Vitamins and minerals use mg or µg, so the expected unit comes from the approved nutrient definitions.
            var requiredUnit = LookupData.Nutrients.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase))?.Unit;
            if (requiredUnit != null && !string.Equals(unit, requiredUnit, StringComparison.OrdinalIgnoreCase)) AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRIENT_UNIT", code + " requires unit “" + requiredUnit + "” but lookup uses “" + unit + "”.");
            var error = NutrientValueRules.Validate(nutrient.Name, unit, amount.Value);
            if (error != null) AddIssue(item, FoodImportIssueLevel.Blocked, "NUTRIENT_VALUE", error);
        }

        private static void ValidateNotes(FoodImportFoodReport item, FoodImportFoodDraft draft, FoodImportLookupReport lookups)
        {
            foreach (var note in draft.HealthNotes ?? new List<FoodImportHealthNoteDraft>())
            {
                if (!Enum.IsDefined(typeof(HealthNoteType), note.NoteType)) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_TYPE", "Health note type is invalid.");
                if (!lookups.Languages.ContainsKey(note.LanguageCode ?? string.Empty)) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_LANGUAGE", "Health note language is missing or inactive: " + note.LanguageCode);
                if (string.IsNullOrWhiteSpace(note.Title) || note.Title.Length > 200 || string.IsNullOrWhiteSpace(note.Body) || note.Body.Length > 4000) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_TEXT", "Health note title/body is missing or exceeds service limits.");
                if ((note.SourceDetail ?? string.Empty).Length > 300) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_DETAIL", "Health note source detail exceeds 300 characters.");
                if (string.IsNullOrWhiteSpace(note.SourceShortName) || !lookups.Sources.ContainsKey(note.SourceShortName)) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_SOURCE", "Health note source is unresolved or inactive: " + (note.SourceShortName ?? "(blank)"));
                if (string.IsNullOrWhiteSpace(note.SourceDetail)) AddIssue(item, FoodImportIssueLevel.Blocked, "HEALTH_NOTE_DETAIL", "Health note source detail is required.");
            }
        }

        private static void ValidateReferences(FoodImportFoodReport item, FoodImportFoodDraft draft, FoodImportLookupReport lookups)
        {
            foreach (var reference in draft.References ?? new List<FoodImportReferenceDraft>())
                if (string.IsNullOrWhiteSpace(reference.SourceShortName) || !lookups.Sources.ContainsKey(reference.SourceShortName)) AddIssue(item, FoodImportIssueLevel.Blocked, "REFERENCE_SOURCE", "Food reference source is unresolved or inactive: " + (reference.SourceShortName ?? "(blank)"));
        }
        private static FoodImportFoodReport FindOrCreate(FoodImportPreflightReport report, FoodImportFoodDraft draft)
        {
            var item = new FoodImportFoodReport { Key = draft.Key, Name = draft.EnglishName, CategoryName = draft.CategoryName };
            report.Foods.Add(item); return item;
        }
        private static void AddIssue(FoodImportFoodReport item, FoodImportIssueLevel level, string code, string message)
        { if (!item.Issues.Any(x => x.Code == code && x.Message == message)) item.Issues.Add(new FoodImportIssue { Level = level, Code = code, Message = message }); }
        private static void AddKey(ISet<string> set, string value)
        { var key = TextNormalizer.FoldForSearch(value); if (!string.IsNullOrWhiteSpace(key)) set.Add(key); }

        private sealed class FoodNutrientLookup
        {
            public int Id { get; set; }
            public string Code { get; set; }
            public string Name { get; set; }
            public string Unit { get; set; }
        }
    }
}
