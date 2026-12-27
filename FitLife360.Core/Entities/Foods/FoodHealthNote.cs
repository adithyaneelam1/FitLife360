using System;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Foods
{
    /// <summary>Health benefit, precaution or protein information for a food, citing a source.</summary>
    public class FoodHealthNote : BaseEntity
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public HealthNoteType NoteType { get; set; }

        public int LanguageId { get; set; }

        public virtual Language Language { get; set; }

        public string Title { get; set; }

        public string Body { get; set; }

        public int? SourceId { get; set; }

        public virtual Source Source { get; set; }

        /// <summary>Where in the source: page, section or table.</summary>
        public string SourceDetail { get; set; }

        public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Unverified;

        /// <summary>Author (Step 2): an author or editor of a note may not verify it.</summary>
        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public string VerifiedByUserId { get; set; }

        public DateTime? VerifiedAtUtc { get; set; }

        public int SortOrder { get; set; }
    }
}
