using System;
using System.Collections.Generic;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Wellness
{
    /// <summary>One dated yoga session. The instructor is an approved trainer profile.</summary>
    public class YogaClass : BaseEntity
    {
        public int TrainerId { get; set; }

        public virtual Trainer Trainer { get; set; }

        public string Title { get; set; }

        public string Slug { get; set; }

        public string Description { get; set; }

        public YogaStyle Style { get; set; }

        public DifficultyLevel Difficulty { get; set; }

        public DateTime StartsAtUtc { get; set; }

        public int DurationMinutes { get; set; }

        public int Capacity { get; set; }

        public decimal Price { get; set; }

        public bool IsOnline { get; set; }

        /// <summary>Address; null for online classes.</summary>
        public string Location { get; set; }

        /// <summary>Shown only to people who booked; null for classes in person.</summary>
        public string MeetingUrl { get; set; }

        public YogaClassStatus Status { get; set; }

        public string CancelReason { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public byte[] RowVersion { get; set; }

        public virtual ICollection<YogaBooking> Bookings { get; set; } = new List<YogaBooking>();
    }
}
