using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Wellness
{
    /// <summary>A member's place in a class: one row per member and class, reused when they book again.</summary>
    public class YogaBooking : BaseEntity
    {
        public int YogaClassId { get; set; }

        public virtual YogaClass YogaClass { get; set; }

        public string MemberUserId { get; set; }

        public YogaBookingStatus Status { get; set; }

        /// <summary>The class price when it was booked.</summary>
        public decimal AgreedPrice { get; set; }

        public byte[] RowVersion { get; set; }
    }
}
