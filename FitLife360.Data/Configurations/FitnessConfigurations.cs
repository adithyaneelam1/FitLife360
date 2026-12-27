using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Fitness;

namespace FitLife360.Data.Configurations
{
    // Delete rules: a gym's plans and a workout plan's rows cascade with their parent. Plans with
    // memberships, exercises used in a plan, and gyms or trainers still referenced cannot be deleted.

    internal sealed class GymConfiguration : EntityTypeConfiguration<Gym>
    {
        public GymConfiguration()
        {
            ToTable("Gyms");
            Property(e => e.OwnerUserId).IsRequired().HasMaxLength(128);
            Property(e => e.Name).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Description).HasMaxLength(4000);
            Property(e => e.AddressLine).IsRequired().HasMaxLength(250);
            Property(e => e.City).IsRequired().HasMaxLength(100);
            Property(e => e.State).IsRequired().HasMaxLength(100);
            Property(e => e.PostalCode).HasMaxLength(20);
            Property(e => e.Phone).HasMaxLength(30);
            Property(e => e.Email).HasMaxLength(256);
            Property(e => e.WebsiteUrl).HasMaxLength(500);
            Property(e => e.OpeningHours).HasMaxLength(500);
            Property(e => e.ReviewNote).HasMaxLength(500);
            Property(e => e.ReviewedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasIndex(e => e.Slug).IsUnique().HasName("UX_Gyms_Slug");
            HasIndex(e => new { e.Status, e.City }).HasName("IX_Gyms_Status_City");
            HasIndex(e => e.OwnerUserId).HasName("IX_Gyms_Owner");
        }
    }

    internal sealed class GymMembershipPlanConfiguration : EntityTypeConfiguration<GymMembershipPlan>
    {
        public GymMembershipPlanConfiguration()
        {
            ToTable("GymMembershipPlans");
            Property(e => e.Name).IsRequired().HasMaxLength(100);
            Property(e => e.Description).HasMaxLength(1000);
            Property(e => e.Price).HasPrecision(10, 2);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Gym).WithMany(g => g.MembershipPlans).HasForeignKey(e => e.GymId).WillCascadeOnDelete(true);

            HasIndex(e => new { e.GymId, e.Name }).IsUnique().HasName("UX_GymMembershipPlans_Gym_Name");
        }
    }

    internal sealed class GymMembershipConfiguration : EntityTypeConfiguration<GymMembership>
    {
        public GymMembershipConfiguration()
        {
            ToTable("GymMemberships");
            Property(e => e.MemberUserId).IsRequired().HasMaxLength(128);
            Property(e => e.StartsOn).HasColumnType("date");
            Property(e => e.EndsOn).HasColumnType("date");
            Property(e => e.AgreedPrice).HasPrecision(10, 2);
            Property(e => e.Note).HasMaxLength(500);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Plan).WithMany(p => p.Memberships).HasForeignKey(e => e.GymMembershipPlanId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.MemberUserId, e.Status }).HasName("IX_GymMemberships_Member_Status");
            HasIndex(e => new { e.GymMembershipPlanId, e.Status }).HasName("IX_GymMemberships_Plan_Status");
        }
    }

    internal sealed class TrainerConfiguration : EntityTypeConfiguration<Trainer>
    {
        public TrainerConfiguration()
        {
            ToTable("Trainers");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.DisplayName).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Bio).HasMaxLength(4000);
            Property(e => e.Specialties).HasMaxLength(500);
            Property(e => e.Certifications).HasMaxLength(1000);
            Property(e => e.City).HasMaxLength(100);
            Property(e => e.ReviewNote).HasMaxLength(500);
            Property(e => e.ReviewedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasOptional(e => e.Gym).WithMany(g => g.Trainers).HasForeignKey(e => e.GymId).WillCascadeOnDelete(false);

            HasIndex(e => e.UserId).IsUnique().HasName("UX_Trainers_User");
            HasIndex(e => e.Slug).IsUnique().HasName("UX_Trainers_Slug");
            HasIndex(e => new { e.Status, e.City }).HasName("IX_Trainers_Status_City");
        }
    }

    internal sealed class ExerciseConfiguration : EntityTypeConfiguration<Exercise>
    {
        public ExerciseConfiguration()
        {
            ToTable("Exercises");
            Property(e => e.Name).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Instructions).IsRequired().HasMaxLength(4000);
            Property(e => e.SafetyNotes).HasMaxLength(2000);
            Property(e => e.VideoUrl).HasMaxLength(500);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasIndex(e => e.Name).IsUnique().HasName("UX_Exercises_Name");
            HasIndex(e => e.Slug).IsUnique().HasName("UX_Exercises_Slug");
            HasIndex(e => new { e.IsPublished, e.PrimaryMuscleGroup }).HasName("IX_Exercises_Published_Muscle");
        }
    }

    internal sealed class WorkoutPlanConfiguration : EntityTypeConfiguration<WorkoutPlan>
    {
        public WorkoutPlanConfiguration()
        {
            ToTable("WorkoutPlans");
            Property(e => e.Name).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.Description).HasMaxLength(4000);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasOptional(e => e.Trainer).WithMany(t => t.WorkoutPlans).HasForeignKey(e => e.TrainerId).WillCascadeOnDelete(false);

            HasIndex(e => e.Slug).IsUnique().HasName("UX_WorkoutPlans_Slug");
            HasIndex(e => new { e.IsPublished, e.Goal }).HasName("IX_WorkoutPlans_Published_Goal");
        }
    }

    internal sealed class WorkoutPlanExerciseConfiguration : EntityTypeConfiguration<WorkoutPlanExercise>
    {
        public WorkoutPlanExerciseConfiguration()
        {
            ToTable("WorkoutPlanExercises");
            Property(e => e.Reps).HasMaxLength(30);
            Property(e => e.Notes).HasMaxLength(500);

            HasRequired(e => e.WorkoutPlan).WithMany(p => p.Exercises).HasForeignKey(e => e.WorkoutPlanId).WillCascadeOnDelete(true);
            HasRequired(e => e.Exercise).WithMany(x => x.PlanExercises).HasForeignKey(e => e.ExerciseId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.WorkoutPlanId, e.DayNumber, e.SortOrder }).IsUnique().HasName("UX_WorkoutPlanExercises_Plan_Day_Order");
        }
    }
}
