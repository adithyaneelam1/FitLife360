using System;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Foods
{
    /// <summary>Append-only audit record of changes to a food and its content.</summary>
    public class FoodAuditEntry
    {
        public long Id { get; set; }

        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public FoodAuditAction Action { get; set; }

        /// <summary>AspNetUsers.Id (no FK: audit outlives user accounts).</summary>
        public string UserId { get; set; }

        public string UserDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;

        public string Details { get; set; }
    }
}
