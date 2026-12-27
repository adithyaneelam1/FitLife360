using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Foods;

namespace FitLife360.Data.Configurations
{
    // Delete rules: a food's own child rows cascade with the food; lookup rows
    // (Category, Language, Source, Nutrient) can never be deleted while referenced.

    internal sealed class FoodCategoryConfiguration : EntityTypeConfiguration<FoodCategory>
    {
        public FoodCategoryConfiguration()
        {
            ToTable("FoodCategories");
            Property(e => e.Name).IsRequired().HasMaxLength(100);
            Property(e => e.Slug).IsRequired().HasMaxLength(120);
            Property(e => e.ImageFolder).IsRequired().HasMaxLength(50);
            Property(e => e.Description).HasMaxLength(1000);
            HasIndex(e => e.Name).IsUnique().HasName("UX_FoodCategories_Name");
            HasIndex(e => e.Slug).IsUnique().HasName("UX_FoodCategories_Slug");
            HasIndex(e => e.ImageFolder).IsUnique().HasName("UX_FoodCategories_ImageFolder");
        }
    }

    internal sealed class FoodCategoryTranslationConfiguration : EntityTypeConfiguration<FoodCategoryTranslation>
    {
        public FoodCategoryTranslationConfiguration()
        {
            ToTable("FoodCategoryTranslations");
            Property(e => e.Name).IsRequired().HasMaxLength(100);

            HasRequired(e => e.FoodCategory).WithMany(c => c.Translations).HasForeignKey(e => e.FoodCategoryId).WillCascadeOnDelete(true);
            HasRequired(e => e.Language).WithMany().HasForeignKey(e => e.LanguageId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.FoodCategoryId, e.LanguageId }).IsUnique().HasName("UX_FoodCategoryTranslations_Category_Language");
        }
    }

    internal sealed class FoodConfiguration : EntityTypeConfiguration<Food>
    {
        public FoodConfiguration()
        {
            ToTable("Foods");
            Property(e => e.Name).IsRequired().HasMaxLength(150);
            Property(e => e.Slug).IsRequired().HasMaxLength(180);
            Property(e => e.ScientificName).HasMaxLength(200);
            Property(e => e.Description).HasMaxLength(4000);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.FoodCategory).WithMany(c => c.Foods).HasForeignKey(e => e.FoodCategoryId).WillCascadeOnDelete(false);

            HasIndex(e => e.Slug).IsUnique().HasName("UX_Foods_Slug");
            HasIndex(e => e.Name).HasName("IX_Foods_Name");
            HasIndex(e => new { e.Status, e.FoodCategoryId }).HasName("IX_Foods_Status_Category");
        }
    }

    internal sealed class FoodNameConfiguration : EntityTypeConfiguration<FoodName>
    {
        public FoodNameConfiguration()
        {
            ToTable("FoodNames");
            Property(e => e.Name).IsRequired().HasMaxLength(200);
            Property(e => e.Transliteration).HasMaxLength(200);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Food).WithMany(f => f.Names).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);
            HasRequired(e => e.Language).WithMany().HasForeignKey(e => e.LanguageId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.FoodId, e.LanguageId, e.Name }).IsUnique().HasName("UX_FoodNames_Food_Language_Name");
            HasIndex(e => e.Name).HasName("IX_FoodNames_Name");
            HasIndex(e => e.Transliteration).HasName("IX_FoodNames_Transliteration");
        }
    }

    internal sealed class FoodVarietyConfiguration : EntityTypeConfiguration<FoodVariety>
    {
        public FoodVarietyConfiguration()
        {
            ToTable("FoodVarieties");
            Property(e => e.Name).IsRequired().HasMaxLength(150);
            Property(e => e.Description).HasMaxLength(1000);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Food).WithMany(f => f.Varieties).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);

            HasIndex(e => new { e.FoodId, e.Name }).IsUnique().HasName("UX_FoodVarieties_Food_Name");
        }
    }

    internal sealed class FoodImageConfiguration : EntityTypeConfiguration<FoodImage>
    {
        public FoodImageConfiguration()
        {
            ToTable("FoodImages");
            Property(e => e.FilePath).IsRequired().HasMaxLength(400);
            Property(e => e.ContentType).IsRequired().HasMaxLength(50);
            Property(e => e.AltText).IsRequired().HasMaxLength(250);
            Property(e => e.Credit).HasMaxLength(250);
            Property(e => e.License).HasMaxLength(150);
            Property(e => e.SourceUrl).HasMaxLength(500);
            Property(e => e.RowVersion).IsRowVersion();

            HasRequired(e => e.Food).WithMany(f => f.Images).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);

            HasIndex(e => e.FilePath).IsUnique().HasName("UX_FoodImages_FilePath");
        }
    }

    internal sealed class FoodHealthNoteConfiguration : EntityTypeConfiguration<FoodHealthNote>
    {
        public FoodHealthNoteConfiguration()
        {
            ToTable("FoodHealthNotes");
            Property(e => e.Title).IsRequired().HasMaxLength(200);
            Property(e => e.Body).IsRequired().HasMaxLength(4000);
            Property(e => e.SourceDetail).HasMaxLength(300);
            Property(e => e.VerifiedByUserId).HasMaxLength(128);
            Property(e => e.CreatedByUserId).HasMaxLength(128);
            Property(e => e.UpdatedByUserId).HasMaxLength(128);

            HasRequired(e => e.Food).WithMany(f => f.HealthNotes).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);
            HasRequired(e => e.Language).WithMany().HasForeignKey(e => e.LanguageId).WillCascadeOnDelete(false);
            HasOptional(e => e.Source).WithMany().HasForeignKey(e => e.SourceId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.FoodId, e.NoteType }).HasName("IX_FoodHealthNotes_Food_Type");
        }
    }

    internal sealed class FoodAuditEntryConfiguration : EntityTypeConfiguration<FoodAuditEntry>
    {
        public FoodAuditEntryConfiguration()
        {
            ToTable("FoodAuditLog");
            Property(e => e.UserId).IsRequired().HasMaxLength(128);
            Property(e => e.UserDisplayName).IsRequired().HasMaxLength(150);
            Property(e => e.Details).HasMaxLength(1000);

            // No cascade: the audit trail is preserved (foods are archived, not deleted).
            HasRequired(e => e.Food).WithMany().HasForeignKey(e => e.FoodId).WillCascadeOnDelete(false);

            HasIndex(e => new { e.FoodId, e.OccurredAtUtc }).HasName("IX_FoodAuditLog_Food_Time");
        }
    }

    internal sealed class FoodReferenceConfiguration : EntityTypeConfiguration<FoodReference>
    {
        public FoodReferenceConfiguration()
        {
            ToTable("FoodReferences");
            HasKey(e => new { e.FoodId, e.SourceId });
            Property(e => e.Note).HasMaxLength(500);

            HasRequired(e => e.Food).WithMany(f => f.References).HasForeignKey(e => e.FoodId).WillCascadeOnDelete(true);
            HasRequired(e => e.Source).WithMany().HasForeignKey(e => e.SourceId).WillCascadeOnDelete(false);
        }
    }
}
