using System;
using System.Collections.Generic;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Foods
{
    /// <summary>
    /// A food in the encyclopedia. Shown publicly only when Status = Published
    /// (publishing additionally requires a verified primary nutrition profile — enforced in Services).
    /// </summary>
    public class Food : BaseEntity
    {
        public int FoodCategoryId { get; set; }

        public virtual FoodCategory FoodCategory { get; set; }

        /// <summary>Primary display name (English).</summary>
        public string Name { get; set; }

        public string Slug { get; set; }

        public string ScientificName { get; set; }

        public string Description { get; set; }

        public FoodStatus Status { get; set; } = FoodStatus.Draft;

        public DateTime? PublishedAtUtc { get; set; }

        /// <summary>AspNetUsers.Id (no FK, so audit data survives user removal).</summary>
        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        /// <summary>Optimistic concurrency token.</summary>
        public byte[] RowVersion { get; set; }

        public virtual ICollection<FoodName> Names { get; set; } = new List<FoodName>();

        public virtual ICollection<FoodVariety> Varieties { get; set; } = new List<FoodVariety>();

        public virtual ICollection<FoodImage> Images { get; set; } = new List<FoodImage>();

        public virtual ICollection<NutritionProfile> NutritionProfiles { get; set; } = new List<NutritionProfile>();

        public virtual ICollection<FoodHealthNote> HealthNotes { get; set; } = new List<FoodHealthNote>();

        public virtual ICollection<FoodReference> References { get; set; } = new List<FoodReference>();
    }
}
