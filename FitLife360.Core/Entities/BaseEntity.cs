using System;

namespace FitLife360.Core.Entities
{
    /// <summary>
    /// Base type for all FitLife360 domain entities (Identity tables excluded).
    /// Audit timestamps are stamped automatically by FitLife360DbContext.SaveChanges.
    /// </summary>
    public abstract class BaseEntity
    {
        public int Id { get; set; }

        public DateTime CreatedAtUtc { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }
    }
}
