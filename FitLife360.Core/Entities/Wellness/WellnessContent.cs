using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Wellness
{
    /// <summary>An article, a guided meditation or a breathing exercise.</summary>
    public class WellnessContent : BaseEntity
    {
        public WellnessContentType Type { get; set; }

        public string Title { get; set; }

        public string Slug { get; set; }

        public string Summary { get; set; }

        public string Body { get; set; }

        public string SafetyNotes { get; set; }

        /// <summary>Where the information comes from; required for articles.</summary>
        public string Sources { get; set; }

        /// <summary>Audio or video link.</summary>
        public string MediaUrl { get; set; }

        /// <summary>Meditations only.</summary>
        public int? DurationMinutes { get; set; }

        // Breathing exercises only: one round is inhale, hold, exhale, hold.
        public int? InhaleSeconds { get; set; }

        public int? HoldSeconds { get; set; }

        public int? ExhaleSeconds { get; set; }

        public int? HoldAfterExhaleSeconds { get; set; }

        public int? Rounds { get; set; }

        public bool IsPublished { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public byte[] RowVersion { get; set; }
    }
}
