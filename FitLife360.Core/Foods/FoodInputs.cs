using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    public class FoodInput
    {
        public int CategoryId { get; set; }

        public string Name { get; set; }

        public string ScientificName { get; set; }

        public string Description { get; set; }
    }

    public class FoodNameInput
    {
        public int LanguageId { get; set; }

        public string Name { get; set; }

        public string Transliteration { get; set; }

        public bool IsPrimary { get; set; }
    }

    public class FoodVarietyInput
    {
        public string Name { get; set; }

        public string Description { get; set; }

        public int SortOrder { get; set; }
    }

    public class HealthNoteInput
    {
        public HealthNoteType NoteType { get; set; }

        public int LanguageId { get; set; }

        public string Title { get; set; }

        public string Body { get; set; }

        public int? SourceId { get; set; }

        public string SourceDetail { get; set; }

        public int SortOrder { get; set; }
    }

    public class NutritionProfileInput
    {
        public int SourceId { get; set; }

        /// <summary>Required: IFCT food code, USDA FDC ID, table/page, …</summary>
        public string SourceReference { get; set; }

        public int? FoodVarietyId { get; set; }

        public PreparationState PreparationState { get; set; } = PreparationState.Raw;

        public string Notes { get; set; }

        /// <summary>NutrientId → amount per 100 g. A null or absent entry means "not available in the source".</summary>
        public IDictionary<int, decimal?> Values { get; set; } = new Dictionary<int, decimal?>();
    }

    public class SourceInput
    {
        public string ShortName { get; set; }

        public string Title { get; set; }

        public string Authors { get; set; }

        public string Organization { get; set; }

        public SourceType SourceType { get; set; }

        public string Edition { get; set; }

        public int? PublicationYear { get; set; }

        public string Url { get; set; }

        public string Doi { get; set; }

        public DateTime? AccessedOnUtc { get; set; }

        public int Priority { get; set; } = 10;

        public string Notes { get; set; }
    }

    public class CategoryInput
    {
        public string Name { get; set; }

        /// <summary>Used only when creating; slug and image folder are fixed afterwards.</summary>
        public string Slug { get; set; }

        /// <summary>Used only when creating.</summary>
        public string ImageFolder { get; set; }

        public string Description { get; set; }

        public int SortOrder { get; set; }
    }
}
