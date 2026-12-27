using System.Collections.Generic;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    public enum ActiveFilter
    {
        Active = 0,
        Inactive = 1,
        All = 2
    }

    // ---------------- Sources ----------------

    public class SourceListCriteria
    {
        public string Query { get; set; }

        public SourceType? Type { get; set; }

        public ActiveFilter Status { get; set; } = ActiveFilter.Active;

        public int Page { get; set; } = 1;

        public int PageSize { get; set; } = 20;
    }

    public class SourceUsage
    {
        public int ProfileCount { get; set; }

        public int HealthNoteCount { get; set; }

        public int ReferenceCount { get; set; }

        public bool IsInUse => ProfileCount + HealthNoteCount + ReferenceCount > 0;
    }

    public class SourceListItem
    {
        public int Id { get; set; }

        public string ShortName { get; set; }

        public string Title { get; set; }

        public string Organization { get; set; }

        public SourceType SourceType { get; set; }

        public int? PublicationYear { get; set; }

        public int Priority { get; set; }

        public bool IsActive { get; set; }

        public SourceUsage Usage { get; set; } = new SourceUsage();
    }

    public class SourceDetails
    {
        public Source Source { get; set; }

        public SourceUsage Usage { get; set; } = new SourceUsage();
    }

    // ---------------- Categories ----------------

    public class CategoryListCriteria
    {
        public string Query { get; set; }

        public ActiveFilter Status { get; set; } = ActiveFilter.All;

        public int Page { get; set; } = 1;

        public int PageSize { get; set; } = 25;
    }

    /// <summary>A category's name in one (non-English) language; Name is null when missing.</summary>
    public class TranslationStatus
    {
        public int LanguageId { get; set; }

        public string LanguageCode { get; set; }

        public string LanguageName { get; set; }

        public string NativeName { get; set; }

        public string Name { get; set; }

        public bool IsMissing => string.IsNullOrEmpty(Name);
    }

    public class CategoryListItem
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string ImageFolder { get; set; }

        public int SortOrder { get; set; }

        public bool IsActive { get; set; }

        public int FoodCount { get; set; }

        public int PublishedFoodCount { get; set; }

        public IReadOnlyList<TranslationStatus> Translations { get; set; } = new List<TranslationStatus>();
    }

    public class CategoryDetails
    {
        public FoodCategory Category { get; set; }

        public int FoodCount { get; set; }

        public int PublishedFoodCount { get; set; }

        /// <summary>One entry per active non-English language.</summary>
        public IReadOnlyList<TranslationStatus> Translations { get; set; } = new List<TranslationStatus>();

        /// <summary>Permanent deletion is allowed only when no food (and so no food history) uses the category.</summary>
        public bool CanDelete => FoodCount == 0;
    }
}
