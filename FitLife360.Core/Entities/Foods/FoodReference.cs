using System;
using FitLife360.Core.Entities.Reference;

namespace FitLife360.Core.Entities.Foods
{
    /// <summary>Link between a food and a general reference source (many-to-many with payload).</summary>
    public class FoodReference
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public int SourceId { get; set; }

        public virtual Source Source { get; set; }

        public string Note { get; set; }

        public int SortOrder { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
