using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Tracking;

namespace FitLife360.Data.Configurations
{
    internal abstract class TrackingEntryConfiguration<T> : EntityTypeConfiguration<T> where T : TrackingEntry
    {
        protected TrackingEntryConfiguration(string table, bool onePerDay = false)
        {
            ToTable(table);
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.LoggedOn).HasColumnType("date");
            Property(e => e.RowVersion).IsRowVersion();
            var index = HasIndex(e => new { e.UserId, e.LoggedOn });
            if (onePerDay)
            {
                index.IsUnique().HasName("UX_" + table + "_User_Date");
            }
            else
            {
                index.HasName("IX_" + table + "_User_Date");
            }
        }
    }

    internal sealed class WeightEntryConfiguration : TrackingEntryConfiguration<WeightEntry>
    {
        public WeightEntryConfiguration()
            : base("WeightEntries", onePerDay: true)
        {
            Property(e => e.WeightKg).HasPrecision(5, 2);
        }
    }

    internal sealed class WaterEntryConfiguration : TrackingEntryConfiguration<WaterEntry>
    {
        public WaterEntryConfiguration()
            : base("WaterEntries")
        {
        }
    }

    internal sealed class FoodLogEntryConfiguration : TrackingEntryConfiguration<FoodLogEntry>
    {
        public FoodLogEntryConfiguration()
            : base("FoodLogEntries")
        {
            Property(e => e.FoodName).IsRequired().HasMaxLength(200);
            Property(e => e.Grams).HasPrecision(6, 1);
            Property(e => e.CaloriesPer100g).HasPrecision(10, 3);
            Property(e => e.ProteinPer100g).HasPrecision(10, 3);
            Property(e => e.CarbohydratePer100g).HasPrecision(10, 3);
            Property(e => e.FatPer100g).HasPrecision(10, 3);

            // Foods are archived, never deleted.
            HasRequired(e => e.Food).WithMany().HasForeignKey(e => e.FoodId).WillCascadeOnDelete(false);
        }
    }

    internal sealed class WorkoutLogConfiguration : TrackingEntryConfiguration<WorkoutLog>
    {
        public WorkoutLogConfiguration()
            : base("WorkoutLogs")
        {
            Property(e => e.PlanName).HasMaxLength(150);
            Property(e => e.ExerciseName).HasMaxLength(150);
            Property(e => e.Name).HasMaxLength(150);
            Property(e => e.Notes).HasMaxLength(1000);

            // The migration creates both keys with ON DELETE SET NULL, which EF6 cannot express:
            // private logs must not stop a trainer or Admin from deleting a plan or exercise.
            HasOptional(e => e.WorkoutPlan).WithMany().HasForeignKey(e => e.WorkoutPlanId).WillCascadeOnDelete(false);
            HasOptional(e => e.Exercise).WithMany().HasForeignKey(e => e.ExerciseId).WillCascadeOnDelete(false);
        }
    }

    internal sealed class TrackingProfileConfiguration : EntityTypeConfiguration<TrackingProfile>
    {
        public TrackingProfileConfiguration()
        {
            ToTable("TrackingProfiles");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.HeightCm).HasPrecision(4, 1);
            Property(e => e.TargetWeightKg).HasPrecision(5, 2);
            Property(e => e.StartWeightKg).HasPrecision(5, 2);
            Property(e => e.RowVersion).IsRowVersion();
            HasIndex(e => e.UserId).IsUnique().HasName("UX_TrackingProfiles_UserId");
        }
    }
}
