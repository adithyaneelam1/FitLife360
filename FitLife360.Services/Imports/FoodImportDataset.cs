using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using Newtonsoft.Json;

namespace FitLife360.Services.Imports
{
    /// <summary>
    /// The starter food data mapped to import drafts. The file (tools/food-sample-review/first-10-foods.json)
    /// is not in the repository; it is embedded in this assembly when it exists at build time. See
    /// docs/food-data.md. Loading it never touches the database.
    /// </summary>
    public sealed class FoodImportDataset
    {
        private const string ResourceName = "FitLife360.Services.Imports.first-10-foods.json";

        private FoodImportDataset()
        {
        }

        public string Name { get; private set; }

        public int Version { get; private set; }

        public IList<FoodImportFoodDraft> Foods { get; private set; }

        /// <summary>Every source the dataset cites; the importer creates the ones that do not exist yet.</summary>
        public IList<SourceInput> Sources { get; private set; }

        /// <summary>Null when this build has no food data.</summary>
        public static FoodImportDataset LoadEmbedded()
        {
            using (var stream = typeof(FoodImportDataset).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                {
                    return null;
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return Parse(reader.ReadToEnd());
                }
            }
        }

        /// <summary>Throws InvalidDataException when the file is malformed or cites an undeclared source.</summary>
        public static FoodImportDataset Parse(string json)
        {
            DatasetJson data;
            try
            {
                data = JsonConvert.DeserializeObject<DatasetJson>(json ?? string.Empty);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("The food dataset is not valid JSON: " + ex.Message, ex);
            }

            if (data?.Foods == null || data.Foods.Count == 0 || data.Sources == null)
            {
                throw new InvalidDataException("The food dataset must contain sources and foods.");
            }

            if (data.Defaults?.NutritionBasisGrams != 100)
            {
                throw new InvalidDataException("Nutrition values must be per 100 g.");
            }

            var shortNames = data.Sources.ToDictionary(s => s.Key, s => s.ShortName);
            return new FoodImportDataset
            {
                Name = data.DatasetName,
                Version = data.DatasetVersion,
                Sources = data.Sources.Select(s => new SourceInput
                {
                    ShortName = s.ShortName,
                    Title = s.Title,
                    Authors = s.Authors,
                    Organization = s.Organization,
                    SourceType = s.SourceType,
                    PublicationYear = s.PublicationYear,
                    Url = s.Url,
                    Notes = s.Note
                }).ToList(),
                Foods = data.Foods.Select(f => ToDraft(f, shortNames)).ToList()
            };
        }

        private static FoodImportFoodDraft ToDraft(FoodJson food, IDictionary<string, string> shortNames)
        {
            string Source(string key)
            {
                if (key == null || !shortNames.TryGetValue(key, out var name))
                {
                    throw new InvalidDataException(food.Name + " cites an undeclared source: " + (key ?? "(blank)"));
                }

                return name;
            }

            // Only the raw/dry record of each food is in the dataset; more would need a reviewed mapping.
            if (food.NutritionProfiles == null || food.NutritionProfiles.Count != 1)
            {
                throw new InvalidDataException(food.Name + " must have exactly one nutrition profile.");
            }

            var profile = food.NutritionProfiles[0];
            if (profile.SourceEnergy != null && profile.SourceEnergy.Unit != "kJ")
            {
                throw new InvalidDataException(food.Name + " has a source energy that is not in kJ.");
            }

            return new FoodImportFoodDraft
            {
                Key = food.Slug,
                CategoryName = food.CategorySlug,
                EnglishName = food.Name,
                ScientificName = food.ScientificName,
                ScientificNameSourceShortName = Source(profile.SourceKey),
                ScientificNameSourceReference = profile.SourceReference,
                Description = food.Description,

                // FoodService creates the English name from the food name itself.
                Names = (food.Names ?? new List<NameJson>()).Where(n => n.LanguageCode != "en").Select(n => new FoodImportNameDraft
                {
                    LanguageCode = n.LanguageCode,
                    Name = n.Name,
                    Transliteration = n.Transliteration
                }).ToList(),
                Varieties = (food.Varieties ?? new List<string>()).Select(v => new FoodImportVarietyDraft { Name = v }).ToList(),
                Nutrition = new FoodImportNutritionDraft
                {
                    SourceShortName = Source(profile.SourceKey),
                    SourceReference = profile.SourceReference,
                    PreparationState = profile.PreparationState,
                    EnergyKjPer100g = profile.SourceEnergy?.Value,
                    ValuesByNutrientCode = profile.ValuesPer100g ?? new Dictionary<string, decimal?>(),
                    Notes = NotesFor(profile)
                },
                HealthNotes = (food.HealthNotes ?? new List<HealthNoteJson>()).Select((n, index) => new FoodImportHealthNoteDraft
                {
                    NoteType = n.Type,
                    LanguageCode = n.LanguageCode,
                    Title = n.Title,
                    Body = n.Body,
                    SourceShortName = Source(n.SourceKey),
                    SourceDetail = n.SourceDetail,
                    SortOrder = index + 1
                }).ToList(),
                References = (food.References ?? new List<ReferenceJson>()).Select((r, index) => new FoodImportReferenceDraft
                {
                    SourceShortName = Source(r.SourceKey),
                    Note = r.Note,
                    SortOrder = index + 1
                }).ToList()
            };
        }

        /// <summary>Keeps the source's own energy figure, micronutrient tables and record URL for the verifying Admin.</summary>
        private static string NotesFor(ProfileJson profile)
        {
            var parts = new List<string> { profile.Notes };
            if (profile.SourceEnergy != null)
            {
                parts.Add("Source energy: " + profile.SourceEnergy.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " kJ.");
            }

            parts.AddRange((profile.SourceMicronutrients ?? new List<MicronutrientJson>()).Select(m => m.Code + ": " + m.SourceReference + "."));
            parts.Add(profile.SourceUrl);
            return string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        }

        // ------------------------------------------------------------------ file format

        private sealed class DatasetJson
        {
            public string DatasetName { get; set; }
            public int DatasetVersion { get; set; }
            public DefaultsJson Defaults { get; set; }
            public List<SourceJson> Sources { get; set; }
            public List<FoodJson> Foods { get; set; }
        }

        private sealed class DefaultsJson
        {
            public int NutritionBasisGrams { get; set; }
        }

        private sealed class SourceJson
        {
            public string Key { get; set; }
            public string ShortName { get; set; }
            public string Title { get; set; }
            public string Authors { get; set; }
            public string Organization { get; set; }
            public SourceType SourceType { get; set; }
            public int? PublicationYear { get; set; }
            public string Url { get; set; }
            public string Note { get; set; }
        }

        private sealed class FoodJson
        {
            public string Name { get; set; }
            public string Slug { get; set; }
            public string CategorySlug { get; set; }
            public string ScientificName { get; set; }
            public string Description { get; set; }
            public List<NameJson> Names { get; set; }
            public List<string> Varieties { get; set; }
            public List<ProfileJson> NutritionProfiles { get; set; }
            public List<HealthNoteJson> HealthNotes { get; set; }
            public List<ReferenceJson> References { get; set; }
        }

        private sealed class NameJson
        {
            public string LanguageCode { get; set; }
            public string Name { get; set; }
            public string Transliteration { get; set; }
        }

        private sealed class ProfileJson
        {
            public string SourceKey { get; set; }
            public string SourceReference { get; set; }
            public string PreparationState { get; set; }
            public Dictionary<string, decimal?> ValuesPer100g { get; set; }
            public EnergyJson SourceEnergy { get; set; }
            public List<MicronutrientJson> SourceMicronutrients { get; set; }
            public string Notes { get; set; }
            public string SourceUrl { get; set; }
        }

        private sealed class EnergyJson
        {
            public decimal Value { get; set; }
            public string Unit { get; set; }
        }

        private sealed class MicronutrientJson
        {
            public string Code { get; set; }
            public string SourceReference { get; set; }
        }

        private sealed class HealthNoteJson
        {
            public HealthNoteType Type { get; set; }
            public string LanguageCode { get; set; }
            public string Title { get; set; }
            public string Body { get; set; }
            public string SourceKey { get; set; }
            public string SourceDetail { get; set; }
        }

        private sealed class ReferenceJson
        {
            public string SourceKey { get; set; }
            public string Note { get; set; }
        }
    }
}
