using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using FitLife360.Services.Nutrition;

namespace FitLife360.Services.Imports
{
    /// <summary>Maps curated draft rows to existing service DTOs. It never calls a service or saves data.</summary>
    public static class FoodImportAdapter
    {
        public static PreparedFoodImport Prepare(FoodImportFoodDraft draft, FoodImportLookupReport lookups)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (lookups == null) throw new ArgumentNullException(nameof(lookups));
            int categoryId;
            if (!lookups.Categories.TryGetValue(draft.CategoryName ?? string.Empty, out categoryId)) return null;

            var prepared = new PreparedFoodImport
            {
                Key = draft.Key,
                ProposedSlug = SlugGenerator.Generate(draft.EnglishName),
                Food = new FoodInput { CategoryId = categoryId, Name = TextNormalizer.Clean(draft.EnglishName), ScientificName = TextNormalizer.Clean(draft.ScientificName), Description = TextNormalizer.Clean(draft.Description) }
            };
            int languageId;
            foreach (var name in draft.Names ?? new List<FoodImportNameDraft>())
            {
                if (lookups.Languages.TryGetValue(name.LanguageCode ?? string.Empty, out languageId))
                    prepared.Names.Add(new FoodNameInput { LanguageId = languageId, Name = TextNormalizer.Clean(name.Name), Transliteration = TextNormalizer.Clean(name.Transliteration), IsPrimary = false });
            }
            var index = 0;
            foreach (var variety in draft.Varieties ?? new List<FoodImportVarietyDraft>())
            {
                prepared.Varieties.Add(new FoodVarietyInput { Name = TextNormalizer.Clean(variety.Name), Description = TextNormalizer.Clean(variety.Description), SortOrder = ++index });
                if (!string.IsNullOrWhiteSpace(variety.Key)) prepared.VarietyIdsByKey[variety.Key] = 0; // resolved after AddVarietyAsync
            }
            if (draft.Nutrition != null)
            {
                int sourceId;
                if (lookups.Sources.TryGetValue(draft.Nutrition.SourceShortName ?? string.Empty, out sourceId))
                {
                    PreparationState state;
                    if (!Enum.TryParse(draft.Nutrition.PreparationState, true, out state)) state = (PreparationState)(-1);
                    var input = new NutritionProfileInput { SourceId = sourceId, SourceReference = TextNormalizer.Clean(draft.Nutrition.SourceReference), PreparationState = state, Notes = TextNormalizer.Clean(draft.Nutrition.Notes) };
                    int nutrientId;
                    if (draft.Nutrition.EnergyKjPer100g.HasValue && lookups.Nutrients.TryGetValue("ENERGY", out nutrientId))
                        input.Values[nutrientId] = KjToKcal(draft.Nutrition.EnergyKjPer100g.Value);
                    foreach (var pair in draft.Nutrition.ValuesByNutrientCode ?? new Dictionary<string, decimal?>())
                        if (pair.Value.HasValue && lookups.Nutrients.TryGetValue(pair.Key, out nutrientId)) input.Values[nutrientId] = pair.Value.Value;
                    prepared.Nutrition = input;
                    prepared.NutritionVarietyKey = draft.Nutrition.VarietyKey;
                }
            }
            index = 0;
            foreach (var note in draft.HealthNotes ?? new List<FoodImportHealthNoteDraft>())
            {
                int langId; int resolvedSourceId;
                int? sourceId = lookups.Sources.TryGetValue(note.SourceShortName ?? string.Empty, out resolvedSourceId) ? resolvedSourceId : (int?)null;
                if (lookups.Languages.TryGetValue(note.LanguageCode ?? string.Empty, out langId))
                    prepared.HealthNotes.Add(new HealthNoteInput { NoteType = note.NoteType, LanguageId = langId, Title = TextNormalizer.Clean(note.Title), Body = TextNormalizer.Clean(note.Body), SourceId = sourceId, SourceDetail = TextNormalizer.Clean(note.SourceDetail), SortOrder = note.SortOrder > 0 ? note.SortOrder : ++index });
            }
            index = 0;
            foreach (var reference in draft.References ?? new List<FoodImportReferenceDraft>())
            {
                int sourceId;
                if (lookups.Sources.TryGetValue(reference.SourceShortName ?? string.Empty, out sourceId))
                    prepared.References.Add(new PreparedFoodImportReference { SourceId = sourceId, Note = TextNormalizer.Clean(reference.Note), SortOrder = reference.SortOrder > 0 ? reference.SortOrder : ++index });
            }
            return prepared;
        }

        /// <summary>1 kcal = 4.184 kJ, rounded to the three decimals the nutrient table stores.</summary>
        public static decimal KjToKcal(decimal kilojoules)
        {
            return decimal.Round(kilojoules / 4.184m, NutrientValueRules.MaxDecimals, MidpointRounding.AwayFromZero);
        }

        public static string ValidateNutritionValue(string nutrientName, string unit, decimal amount)
        {
            return NutrientValueRules.Validate(nutrientName, unit, amount);
        }
    }
}
