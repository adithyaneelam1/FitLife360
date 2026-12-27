using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Nutrition;

namespace FitLife360.Data.Configurations
{
    internal sealed class NutritionProfileConfiguration : EntityTypeConfiguration<NutritionProfile>
    {
        public NutritionProfileConfiguration()
        {
            ToTable("NutritionProfiles");
            Property(e => e.SourceReference).IsRequired().HasMaxLength(100);
            Property(e => e.Notes).HasMaxLength(1000);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.VerifiedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Food).WithMany(f => f.NutritionProfiles).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);

            // No cascade: Food -> FoodVariety already cascades, SQL Server forbids a second cascade path.
            HasOptional(e => e.FoodVariety).WithMany().HasForeignKey(e => e.FoodVarietyId).WillCascadeOnDelete(false);

            // A source can never be removed while any profile cites it.
            HasRequired(e => e.Source).WithMany().HasForeignKey(e => e.SourceId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.FoodId, e.VerificationStatus, e.IsPrimary }).HasName("IX_NutritionProfiles_Food_Status_Primary");
        }
    }

    internal sealed class NutrientValueConfiguration : EntityTypeConfiguration<NutrientValue>
    {
        public NutrientValueConfiguration()
        {
            ToTable("NutrientValues");
            HasKey(e => new { e.NutritionProfileId, e.NutrientId });
            Property(e => e.Amount).HasPrecision(10, 3);

            HasRequired(e => e.NutritionProfile).WithMany(p => p.Values).HasForeignKey(e => e.NutritionProfileId).WillCascadeOnDelete(true);
            HasRequired(e => e.Nutrient).WithMany().HasForeignKey(e => e.NutrientId).WillCascadeOnDelete(false);

            // Supports "filter by protein / calories" range queries.
            HasIndex(e => new { e.NutrientId, e.Amount }).HasName("IX_NutrientValues_Nutrient_Amount");
        }
    }

    internal sealed class NutritionProfileHistoryEntryConfiguration : EntityTypeConfiguration<NutritionProfileHistoryEntry>
    {
        public NutritionProfileHistoryEntryConfiguration()
        {
            ToTable("NutritionProfileHistory");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.UserDisplayName).IsRequired().HasMaxLength(150);
            Property(e => e.Note).HasMaxLength(1000);

            // No cascade: verification history is preserved. A profile (and so its food) with
            // history cannot be hard-deleted — foods are archived instead.
            HasRequired(e => e.NutritionProfile).WithMany(p => p.History).HasForeignKey(e => e.NutritionProfileId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.NutritionProfileId, e.OccurredAtUtc }).HasName("IX_NutritionProfileHistory_Profile_Time");
        }
    }
}
