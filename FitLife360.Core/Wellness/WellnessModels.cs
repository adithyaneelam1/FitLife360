using System;
using System.Collections.Generic;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Wellness
{
    public class YogaClassCriteria
    {
        public string Query { get; set; }

        /// <summary>Trainer slug.</summary>
        public string Instructor { get; set; }

        public YogaStyle? Style { get; set; }

        public DifficultyLevel? Difficulty { get; set; }

        public bool? Online { get; set; }

        public int Page { get; set; } = 1;
    }

    public class YogaClassRow
    {
        public YogaClass Class { get; set; }

        public Trainer Instructor { get; set; }

        public int Booked { get; set; }

        public int PlacesLeft => Math.Max(0, Class.Capacity - Booked);
    }

    public class YogaClassDetails : YogaClassRow
    {
        /// <summary>True when the viewer teaches this class.</summary>
        public bool IsOwn { get; set; }

        /// <summary>True when the viewer has a current booking.</summary>
        public bool IsBooked { get; set; }
    }

    public class InstructorRow
    {
        public Trainer Trainer { get; set; }

        public int UpcomingClasses { get; set; }
    }

    public class YogaBookingRow
    {
        public int Id { get; set; }

        public string ClassTitle { get; set; }

        public string InstructorName { get; set; }

        public DateTime StartsAtUtc { get; set; }

        public int DurationMinutes { get; set; }

        public bool IsOnline { get; set; }

        public string Location { get; set; }

        public string MeetingUrl { get; set; }

        public YogaClassStatus ClassStatus { get; set; }

        public string CancelReason { get; set; }

        public YogaBookingStatus Status { get; set; }

        public decimal AgreedPrice { get; set; }

        public byte[] RowVersion { get; set; }
    }

    public class ParticipantRow
    {
        public string Name { get; set; }

        public string Email { get; set; }

        public decimal AgreedPrice { get; set; }
    }

    public class WellnessCriteria
    {
        public string Query { get; set; }

        public WellnessContentType? Type { get; set; }

        public int Page { get; set; } = 1;
    }
}
