using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;

namespace FitLife360.Data.Configurations
{
    internal sealed class LanguageConfiguration : EntityTypeConfiguration<Language>
    {
        public LanguageConfiguration()
        {
            ToTable("Languages");
            Property(e => e.Code).IsRequired().HasMaxLength(10);
            Property(e => e.Name).IsRequired().HasMaxLength(100);
            Property(e => e.NativeName).IsRequired().HasMaxLength(100);
            HasIndex(e => e.Code).IsUnique().HasName("UX_Languages_Code");
        }
    }

    internal sealed class SourceConfiguration : EntityTypeConfiguration<Source>
    {
        public SourceConfiguration()
        {
            ToTable("Sources");
            Property(e => e.ShortName).IsRequired().HasMaxLength(50);
            Property(e => e.Title).IsRequired().HasMaxLength(300);
            Property(e => e.Authors).HasMaxLength(500);
            Property(e => e.Organization).HasMaxLength(300);
            Property(e => e.Edition).HasMaxLength(100);
            Property(e => e.Url).HasMaxLength(500);
            Property(e => e.Doi).HasMaxLength(200);
            Property(e => e.Notes).HasMaxLength(2000);
            HasIndex(e => e.ShortName).IsUnique().HasName("UX_Sources_ShortName");
        }
    }

    internal sealed class NutrientConfiguration : EntityTypeConfiguration<Nutrient>
    {
        public NutrientConfiguration()
        {
            ToTable("Nutrients");
            Property(e => e.Code).IsRequired().HasMaxLength(50);
            Property(e => e.Name).IsRequired().HasMaxLength(100);
            Property(e => e.Unit).IsRequired().HasMaxLength(10);
            HasIndex(e => e.Code).IsUnique().HasName("UX_Nutrients_Code");
        }
    }
}
