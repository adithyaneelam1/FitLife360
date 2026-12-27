using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Wellness;

namespace FitLife360.Data.Configurations
{
    // Nothing cascades: a trainer with classes, or a class with bookings, cannot be deleted.

    internal sealed class YogaClassConfiguration : EntityTypeConfiguration<YogaClass>
    {
        public YogaClassConfiguration()
        {
            ToTable("YogaClasses");
            Property(e => e.Title).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Description).IsRequired().HasMaxLength(4000);
            Property(e => e.Price).HasPrecision(10, 2);
            Property(e => e.Location).HasMaxLength(250);
            Property(e => e.MeetingUrl).HasMaxLength(500);
            Property(e => e.CancelReason).HasMaxLength(500);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Trainer).WithMany().HasForeignKey(e => e.TrainerId).WillCascadeOnDelete(false);

            HasIndex(e => e.Slug).IsUnique().HasName("UX_YogaClasses_Slug");
            HasIndex(e => new { e.Status, e.StartsAtUtc }).HasName("IX_YogaClasses_Status_StartsAtUtc");
        }
    }

    internal sealed class YogaBookingConfiguration : EntityTypeConfiguration<YogaBooking>
    {
        public YogaBookingConfiguration()
        {
            ToTable("YogaBookings");
            Property(e => e.MemberUserId).IsRequired().HasMaxLength(128);
            Property(e => e.AgreedPrice).HasPrecision(10, 2);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.YogaClass).WithMany(c => c.Bookings).HasForeignKey(e => e.YogaClassId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.YogaClassId, e.MemberUserId }).IsUnique().HasName("UX_YogaBookings_Class_Member");
            HasIndex(e => e.MemberUserId).HasName("IX_YogaBookings_MemberUserId");
        }
    }

    internal sealed class WellnessContentConfiguration : EntityTypeConfiguration<WellnessContent>
    {
        public WellnessContentConfiguration()
        {
            ToTable("WellnessContents");
            Property(e => e.Title).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Summary).IsRequired().HasMaxLength(300);
            Property(e => e.Body).IsRequired().IsMaxLength();
            Property(e => e.SafetyNotes).HasMaxLength(2000);
            Property(e => e.Sources).HasMaxLength(2000);
            Property(e => e.MediaUrl).HasMaxLength(500);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasIndex(e => e.Slug).IsUnique().HasName("UX_WellnessContents_Slug");
            HasIndex(e => new { e.Type, e.Title }).IsUnique().HasName("UX_WellnessContents_Type_Title");
        }
    }
}
