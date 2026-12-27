using System;
using System.Collections.Generic;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Nutrition
{
    /// <summary>
    /// Nutrient values for a food (optionally one variety) as published by ONE cited source.
    /// Basis is always per 100 g edible portion. Only a Verified profile flagged IsPrimary is shown publicly.
    /// </summary>
    public class NutritionProfile : BaseEntity
    {
        public const int BasisGrams = 100;

        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public int? FoodVarietyId { get; set; }

        public virtual FoodVariety FoodVariety { get; set; }

        public int SourceId { get; set; }

        public virtual Source Source { get; set; }

        /// <summary>Required locator inside the source: IFCT food code, USDA FDC ID, table/page, …</summary>
        public string SourceReference { get; set; }

        public PreparationState PreparationState { get; set; } = PreparationState.Raw;

        public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Unverified;

        public bool IsPrimary { get; set; }

        public string Notes { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public string VerifiedByUserId { get; set; }

        public DateTime? VerifiedAtUtc { get; set; }

        public byte[] RowVersion { get; set; }

        /// <summary>A missing nutrient row means "not available in the source" — never zero.</summary>
        public virtual ICollection<NutrientValue> Values { get; set; } = new List<NutrientValue>();

        public virtual ICollection<NutritionProfileHistoryEntry> History { get; set; } = new List<NutritionProfileHistoryEntry>();
    }
}
