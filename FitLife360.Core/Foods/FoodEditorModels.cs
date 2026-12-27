using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    /// <summary>Everything the admin food editor shows (Overview, Names, Varieties, Images tabs).</summary>
    public class FoodEditorData
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string ScientificName { get; set; }

        public string Description { get; set; }

        public int CategoryId { get; set; }

        public string CategoryName { get; set; }

        public string CategoryImageFolder { get; set; }

        public FoodStatus Status { get; set; }

        public byte[] RowVersion { get; set; }

        public DateTime CreatedAtUtc { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        public string TeluguName { get; set; }

        public string HindiName { get; set; }

        public IReadOnlyList<FoodNameRow> Names { get; set; } = new List<FoodNameRow>();

        public IReadOnlyList<FoodVarietyRow> Varieties { get; set; } = new List<FoodVarietyRow>();

        public IReadOnlyList<FoodImageRow> Images { get; set; } = new List<FoodImageRow>();

        public IReadOnlyList<PublishCheck> Checklist { get; set; } = new List<PublishCheck>();

        public IReadOnlyList<FoodAuditRow> RecentChanges { get; set; } = new List<FoodAuditRow>();

        /// <summary>Nutrition profiles of this food (primary first).</summary>
        public IReadOnlyList<NutritionProfileRow> NutritionProfiles { get; set; } = new List<NutritionProfileRow>();

        public IReadOnlyList<FoodHealthNoteRow> HealthNotes { get; set; } = new List<FoodHealthNoteRow>();

        public IReadOnlyList<FoodHealthNoteAuditRow> HealthNoteRejections { get; set; } = new List<FoodHealthNoteAuditRow>();

        public IReadOnlyList<FoodReferenceRow> References { get; set; } = new List<FoodReferenceRow>();

        /// <summary>Active sources a profile can cite.</summary>
        public IReadOnlyList<SourceOption> Sources { get; set; } = new List<SourceOption>();

        /// <summary>Active languages a name can be added in.</summary>
        public IReadOnlyList<LanguageOption> Languages { get; set; } = new List<LanguageOption>();
    }

    public class LanguageOption
    {
        public int Id { get; set; }

        public string Code { get; set; }

        public string Name { get; set; }

        public string NativeName { get; set; }
    }

    /// <summary>A citable source as shown in the nutrition profile form.</summary>
    public class SourceOption
    {
        public int Id { get; set; }

        public string ShortName { get; set; }

        public string Title { get; set; }

        public int Priority { get; set; }

        public bool IsActive { get; set; }
    }

    public class FoodNameRow
    {
        public int Id { get; set; }

        public int LanguageId { get; set; }

        public string LanguageCode { get; set; }

        public string LanguageName { get; set; }

        public string NativeLanguageName { get; set; }

        public string Name { get; set; }

        public string Transliteration { get; set; }

        public bool IsPrimary { get; set; }

        /// <summary>The English primary name mirrors the food's main name: edited on Overview, never removed.</summary>
        public bool IsMainName { get; set; }

        public byte[] RowVersion { get; set; }
    }

    public class FoodVarietyRow
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public int SortOrder { get; set; }

        public int ProfileCount { get; set; }

        public bool CanRemove => ProfileCount == 0;

        public byte[] RowVersion { get; set; }
    }

    public class FoodImageRow
    {
        public int Id { get; set; }

        public string FilePath { get; set; }

        public string ContentType { get; set; }

        public int FileSizeBytes { get; set; }

        public string AltText { get; set; }

        public string Credit { get; set; }

        public string License { get; set; }

        public string SourceUrl { get; set; }

        public bool IsPrimary { get; set; }

        public int SortOrder { get; set; }

        public bool HasCreditAndLicense => !string.IsNullOrWhiteSpace(Credit) && !string.IsNullOrWhiteSpace(License);

        public byte[] RowVersion { get; set; }
    }

    public class FoodAuditRow
    {
        public FoodAuditAction Action { get; set; }

        public string Details { get; set; }

        public string UserDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; }
    }

    public class FoodHealthNoteRow
    {
        public int Id { get; set; }
        public HealthNoteType NoteType { get; set; }
        public int LanguageId { get; set; }
        public string LanguageName { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public int? SourceId { get; set; }
        public string SourceShortName { get; set; }
        public string SourceTitle { get; set; }
        public string SourceDetail { get; set; }
        public VerificationStatus VerificationStatus { get; set; }
        public string CreatedByUserId { get; set; }
        public string CreatedByDisplayName { get; set; }
        public string UpdatedByUserId { get; set; }
        public string UpdatedByDisplayName { get; set; }
        public string VerifiedByDisplayName { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }
        public DateTime? VerifiedAtUtc { get; set; }
        public int SortOrder { get; set; }
        public IReadOnlyList<FoodHealthNoteAuditRow> Rejections { get; set; } = new List<FoodHealthNoteAuditRow>();
    }

    public class FoodHealthNoteAuditRow
    {
        public int HealthNoteId { get; set; }
        public string UserDisplayName { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string Reason { get; set; }
    }

    public class FoodReferenceRow
    {
        public int FoodId { get; set; }
        public string FoodName { get; set; }
        public int SourceId { get; set; }
        public string SourceShortName { get; set; }
        public string SourceTitle { get; set; }
        public string Note { get; set; }
        public int SortOrder { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public int NutritionProfileCount { get; set; }
        public int HealthNoteCount { get; set; }
        public bool IsLastPublishedReference { get; set; }
        public bool CanRemove => NutritionProfileCount == 0 && HealthNoteCount == 0 && !IsLastPublishedReference;
    }
}
