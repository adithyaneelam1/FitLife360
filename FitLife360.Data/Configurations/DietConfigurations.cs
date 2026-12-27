using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Diet;

namespace FitLife360.Data.Configurations
{
    internal sealed class FoodDietInfoConfiguration : EntityTypeConfiguration<FoodDietInfo>
    {
        public FoodDietInfoConfiguration()
        {
            ToTable("FoodDietInfo");
            Property(e => e.Basis).IsRequired().HasMaxLength(500);
            Property(e => e.ConfirmedByUserId).IsRequired().HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();
            HasIndex(e => e.FoodId).IsUnique().HasName("UX_FoodDietInfo_FoodId");
            HasRequired(e => e.Food).WithMany().HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);
        }
    }

    internal sealed class DietPreferencesConfiguration : EntityTypeConfiguration<DietPreferences>
    {
        public DietPreferencesConfiguration()
        {
            ToTable("DietPreferences");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();
            HasIndex(e => e.UserId).IsUnique().HasName("UX_DietPreferences_UserId");
        }
    }

    internal sealed class DietLeftOutFoodConfiguration : EntityTypeConfiguration<DietLeftOutFood>
    {
        public DietLeftOutFoodConfiguration()
        {
            ToTable("DietLeftOutFoods");
            HasKey(e => new { e.DietPreferencesId, e.FoodId });
            HasRequired(e => e.DietPreferences).WithMany(p => p.LeftOutFoods).HasForeignKey(e => e.DietPreferencesId).WillCascadeOnDelete(true);
            HasRequired(e => e.Food).WithMany().HasForeignKey(e => e.FoodId).WillCascadeOnDelete(false);
        }
    }

    internal sealed class MealPlanConfiguration : EntityTypeConfiguration<MealPlan>
    {
        public MealPlanConfiguration()
        {
            ToTable("MealPlans");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.Name).IsRequired().HasMaxLength(100);
            Property(e => e.StartsOn).HasColumnType("date");
            Property(e => e.RowVersion).IsRowVersion();
            HasIndex(e => new { e.UserId, e.StartsOn }).HasName("IX_MealPlans_User_StartsOn");
        }
    }

    internal sealed class MealPlanItemConfiguration : EntityTypeConfiguration<MealPlanItem>
    {
        public MealPlanItemConfiguration()
        {
            ToTable("MealPlanItems");
            Property(e => e.FoodName).IsRequired().HasMaxLength(200);
            Property(e => e.Grams).HasPrecision(6, 1);
            Property(e => e.CaloriesPer100g).HasPrecision(10, 3);
            Property(e => e.ProteinPer100g).HasPrecision(10, 3);
            Property(e => e.CarbohydratePer100g).HasPrecision(10, 3);
            Property(e => e.FatPer100g).HasPrecision(10, 3);
            HasRequired(e => e.MealPlan).WithMany(p => p.Items).HasForeignKey(e => e.MealPlanId).WillCascadeOnDelete(true);

            // Foods are archived, never deleted.
            HasRequired(e => e.Food).WithMany().HasForeignKey(e => e.FoodId).WillCascadeOnDelete(false);
        }
    }
}
