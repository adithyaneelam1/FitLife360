using System;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Nutrition
{
    /// <summary>
    /// Append-only verification history of a nutrition profile. It also records every editor,
    /// which is how "the person who entered or edited cannot verify" is checked.
    /// </summary>
    public class NutritionProfileHistoryEntry
    {
        public long Id { get; set; }

        public int NutritionProfileId { get; set; }

        public virtual NutritionProfile NutritionProfile { get; set; }

        public NutritionProfileAction Action { get; set; }

        public VerificationStatus StatusBefore { get; set; }

        public VerificationStatus StatusAfter { get; set; }

        /// <summary>AspNetUsers.Id (no FK: history must outlive user accounts).</summary>
        public string UserId { get; set; }

        /// <summary>Name snapshot at the time of the action.</summary>
        public string UserDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;

        public string Note { get; set; }
    }
}
