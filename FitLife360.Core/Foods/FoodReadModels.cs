using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    // ---------------- Public search ----------------

    public enum FoodSearchSort
    {
        NameAscending = 0,
        ProteinDescending = 1,
        CaloriesAscending = 2
    }

    public class FoodSearchCriteria
    {
        public string Query { get; set; }

        public string CategorySlug { get; set; }

        public decimal? MinCalories { get; set; }

        public decimal? MaxCalories { get; set; }

        public decimal? MinProtein { get; set; }

        public decimal? MaxProtein { get; set; }

        public FoodSearchSort Sort { get; set; }

        public int Page { get; set; } = 1;

        public int PageSize { get; set; } = 24;
    }

    public class FoodSearchItem
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string CategoryName { get; set; }

        public string CategorySlug { get; set; }

        public string TeluguName { get; set; }

        public string HindiName { get; set; }

        public string ImagePath { get; set; }

        public string ImageAltText { get; set; }

        /// <summary>kcal per 100 g from the verified primary profile; null = not available.</summary>
        public decimal? Calories { get; set; }

        /// <summary>g per 100 g from the verified primary profile; null = not available.</summary>
        public decimal? Protein { get; set; }

        /// <summary>Why the item matched the query, e.g. "Hindi name", "Telugu transliteration".</summary>
        public string MatchedOn { get; set; }
    }

    public class FoodSearchResult
    {
        public FoodSearchCriteria Criteria { get; set; }

        public IReadOnlyList<FoodSearchItem> Items { get; set; } = new List<FoodSearchItem>();

        public int TotalCount { get; set; }

        public int TotalPages => Criteria == null || Criteria.PageSize <= 0 ? 0 : (TotalCount + Criteria.PageSize - 1) / Criteria.PageSize;
    }

    /// <summary>A public category card. ImagePath uses an eligible food image when one exists.</summary>
    public class PublicFoodCategory
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string EnglishName { get; set; }

        public string Slug { get; set; }

        public string Description { get; set; }

        public string ImagePath { get; set; }

        public int FoodCount { get; set; }
    }

    /// <summary>A selection option for comparing foods that are publicly visible.</summary>
    public class FoodComparisonOption
    {
        public string Name { get; set; }

        public string Slug { get; set; }
    }

    // ---------------- Public details ----------------

    public class FoodDetails
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string ScientificName { get; set; }

        public string Description { get; set; }

        public string CategoryName { get; set; }

        public string CategorySlug { get; set; }

        public IReadOnlyList<FoodNameItem> Names { get; set; } = new List<FoodNameItem>();

        public IReadOnlyList<FoodVarietyItem> Varieties { get; set; } = new List<FoodVarietyItem>();

        public IReadOnlyList<FoodImageItem> Images { get; set; } = new List<FoodImageItem>();

        public NutritionPanel Nutrition { get; set; }

        public IReadOnlyList<HealthNoteItem> Benefits { get; set; } = new List<HealthNoteItem>();

        public IReadOnlyList<HealthNoteItem> Precautions { get; set; } = new List<HealthNoteItem>();

        public IReadOnlyList<HealthNoteItem> ProteinInformation { get; set; } = new List<HealthNoteItem>();

        /// <summary>Numbered reference list; health notes cite by Number.</summary>
        public IReadOnlyList<ReferenceItem> References { get; set; } = new List<ReferenceItem>();
    }

    public class FoodNameItem
    {
        public string LanguageCode { get; set; }

        public string LanguageName { get; set; }

        public string NativeLanguageName { get; set; }

        public string Name { get; set; }

        public string Transliteration { get; set; }

        public bool IsPrimary { get; set; }
    }

    public class FoodVarietyItem
    {
        public string Name { get; set; }

        public string Description { get; set; }
    }

    public class FoodImageItem
    {
        public string FilePath { get; set; }

        public string AltText { get; set; }

        public string Credit { get; set; }

        public string License { get; set; }

        public string SourceUrl { get; set; }

        public bool IsPrimary { get; set; }
    }

    public class NutritionPanel
    {
        public int BasisGrams { get; set; }

        public PreparationState PreparationState { get; set; }

        public string VarietyName { get; set; }

        public string SourceShortName { get; set; }

        public string SourceTitle { get; set; }

        public string SourceReference { get; set; }

        public int SourceReferenceNumber { get; set; }

        public DateTime? VerifiedAtUtc { get; set; }

        /// <summary>Every active nutrient, in display order; Amount null = not available.</summary>
        public IReadOnlyList<NutrientAmount> Nutrients { get; set; } = new List<NutrientAmount>();
    }

    public class NutrientAmount
    {
        public string Code { get; set; }

        public string Name { get; set; }

        public string Unit { get; set; }

        public NutrientGroup Group { get; set; }

        public bool IsCore { get; set; }

        public decimal? Amount { get; set; }
    }

    public class HealthNoteItem
    {
        public string Title { get; set; }

        public string Body { get; set; }

        public string SourceDetail { get; set; }

        public int? ReferenceNumber { get; set; }
    }

    public class ReferenceItem
    {
        public int Number { get; set; }

        public int SourceId { get; set; }

        public string ShortName { get; set; }

        public string Title { get; set; }

        public string Authors { get; set; }

        public string Organization { get; set; }

        public int? PublicationYear { get; set; }

        public string Edition { get; set; }

        public string Url { get; set; }

        public string Doi { get; set; }

        public string Note { get; set; }
    }

    // ---------------- Comparison ----------------

    public enum ComparisonWinner
    {
        /// <summary>At least one value missing: no comparison is made.</summary>
        None = 0,
        First = 1,
        Second = 2,
        Equal = 3
    }

    public class FoodComparison
    {
        public FoodComparisonSide First { get; set; }

        public FoodComparisonSide Second { get; set; }

        /// <summary>True when the two foods' nutrition comes from different sources.</summary>
        public bool SourcesDiffer { get; set; }

        public IReadOnlyList<ComparisonRow> Rows { get; set; } = new List<ComparisonRow>();
    }

    public class FoodComparisonSide
    {
        public string Name { get; set; }

        public string Slug { get; set; }

        public string TeluguName { get; set; }

        public string HindiName { get; set; }

        public string ImagePath { get; set; }

        public string SourceShortName { get; set; }

        public string SourceReference { get; set; }

        public PreparationState PreparationState { get; set; }
    }

    public class ComparisonRow
    {
        public string Code { get; set; }

        public string Name { get; set; }

        public string Unit { get; set; }

        public NutrientGroup Group { get; set; }

        public decimal? First { get; set; }

        public decimal? Second { get; set; }

        public ComparisonWinner Higher { get; set; }
    }

    // ---------------- Admin ----------------

    public enum NutritionDataFilter
    {
        Any = 0,
        Verified = 1,
        AwaitingVerification = 2,
        NoData = 3
    }

    public class AdminFoodListCriteria
    {
        public string Query { get; set; }

        public int? CategoryId { get; set; }

        public FoodStatus? Status { get; set; }

        public NutritionDataFilter NutritionData { get; set; }

        public int Page { get; set; } = 1;

        public int PageSize { get; set; } = 25;
    }

    public class AdminFoodListItem
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string TeluguName { get; set; }

        public string HindiName { get; set; }

        public string CategoryName { get; set; }

        public FoodStatus Status { get; set; }

        public string NutritionSourceShortName { get; set; }

        public bool HasVerifiedPrimaryProfile { get; set; }

        public bool HasUnverifiedProfile { get; set; }

        public bool HasAnyProfile { get; set; }

        public int ImageCount { get; set; }

        public bool HasPrimaryImage { get; set; }

        public string PrimaryImagePath { get; set; }

        /// <summary>Published AND has a verified primary profile (what the public actually sees).</summary>
        public bool IsPubliclyVisible { get; set; }

        public DateTime LastChangedUtc { get; set; }
    }

    public class AdminFoodList
    {
        public IReadOnlyList<AdminFoodListItem> Items { get; set; } = new List<AdminFoodListItem>();

        public int TotalCount { get; set; }

        public int CountAll { get; set; }

        public int CountPublished { get; set; }

        public int CountDraft { get; set; }

        public int CountArchived { get; set; }

        public int CountAwaitingVerification { get; set; }
    }

    public class VerificationQueueItem
    {
        public int ProfileId { get; set; }

        public int FoodId { get; set; }

        public string FoodName { get; set; }

        public string SourceShortName { get; set; }

        public string SourceReference { get; set; }

        public string VarietyName { get; set; }

        public int ValueCount { get; set; }

        public DateTime LastChangedUtc { get; set; }

        public bool CanVerify { get; set; }

        public string CannotVerifyReason { get; set; }
    }

    public class ProfileHistoryItem
    {
        public NutritionProfileAction Action { get; set; }

        public VerificationStatus StatusBefore { get; set; }

        public VerificationStatus StatusAfter { get; set; }

        public string UserId { get; set; }

        public string UserDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; }

        public string Note { get; set; }
    }

    /// <summary>One nutrition profile as listed on the food editor's Nutrition tab.</summary>
    public class NutritionProfileRow
    {
        public int Id { get; set; }

        public int SourceId { get; set; }

        public string SourceShortName { get; set; }

        public string SourceReference { get; set; }

        public int? FoodVarietyId { get; set; }

        public string VarietyName { get; set; }

        public PreparationState PreparationState { get; set; }

        public VerificationStatus VerificationStatus { get; set; }

        public bool IsPrimary { get; set; }

        public string Notes { get; set; }

        /// <summary>How many of the approved nutrients have a value (absent = not available in the source).</summary>
        public int ValueCount { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public DateTime CreatedAtUtc { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }

        public string VerifiedByUserId { get; set; }

        public DateTime? VerifiedAtUtc { get; set; }

        public byte[] RowVersion { get; set; }

        public DateTime LastChangedUtc => UpdatedAtUtc ?? CreatedAtUtc;
    }

    /// <summary>A nutrient definition plus the amount this profile stores for it (null = not available).</summary>
    public class NutrientEntry
    {
        public int NutrientId { get; set; }

        public string Code { get; set; }

        public string Name { get; set; }

        public string Unit { get; set; }

        public NutrientGroup Group { get; set; }

        public bool IsCore { get; set; }

        public int SortOrder { get; set; }

        public decimal? Amount { get; set; }
    }

    /// <summary>Everything needed to edit one nutrition profile (all 27 approved nutrients, values as stored).</summary>
    public class NutritionProfileEdit
    {
        public int Id { get; set; }

        public int FoodId { get; set; }

        public string FoodName { get; set; }

        public FoodStatus FoodStatus { get; set; }

        public int SourceId { get; set; }

        public string SourceReference { get; set; }

        public int? FoodVarietyId { get; set; }

        public PreparationState PreparationState { get; set; }

        public string Notes { get; set; }

        public VerificationStatus VerificationStatus { get; set; }

        public bool IsPrimary { get; set; }

        public byte[] RowVersion { get; set; }

        /// <summary>Every active nutrient in display order; Amount null means "not available in the source".</summary>
        public IReadOnlyList<NutrientEntry> Nutrients { get; set; } = new List<NutrientEntry>();

        public int ValueCount => Nutrients.Count(n => n.Amount.HasValue);
    }
}
