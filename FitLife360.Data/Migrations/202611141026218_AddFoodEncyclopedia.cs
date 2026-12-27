namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddFoodEncyclopedia : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.FoodCategories",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Name = c.String(nullable: false, maxLength: 100),
                        Slug = c.String(nullable: false, maxLength: 120),
                        ImageFolder = c.String(nullable: false, maxLength: 50),
                        Description = c.String(maxLength: 1000),
                        SortOrder = c.Int(nullable: false),
                        IsActive = c.Boolean(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.Name, unique: true, name: "UX_FoodCategories_Name")
                .Index(t => t.Slug, unique: true, name: "UX_FoodCategories_Slug")
                .Index(t => t.ImageFolder, unique: true, name: "UX_FoodCategories_ImageFolder");
            
            CreateTable(
                "dbo.Foods",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodCategoryId = c.Int(nullable: false),
                        Name = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        ScientificName = c.String(maxLength: 200),
                        Description = c.String(maxLength: 4000),
                        Status = c.Int(nullable: false),
                        PublishedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.FoodCategories", t => t.FoodCategoryId)
                .Index(t => new { t.Status, t.FoodCategoryId }, name: "IX_Foods_Status_Category")
                .Index(t => t.Name, name: "IX_Foods_Name")
                .Index(t => t.Slug, unique: true, name: "UX_Foods_Slug");
            
            CreateTable(
                "dbo.FoodHealthNotes",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        NoteType = c.Int(nullable: false),
                        LanguageId = c.Int(nullable: false),
                        Title = c.String(nullable: false, maxLength: 200),
                        Body = c.String(nullable: false, maxLength: 4000),
                        SourceId = c.Int(),
                        SourceDetail = c.String(maxLength: 300),
                        VerificationStatus = c.Int(nullable: false),
                        VerifiedByUserId = c.String(maxLength: 128),
                        VerifiedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        SortOrder = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .ForeignKey("dbo.Languages", t => t.LanguageId)
                .ForeignKey("dbo.Sources", t => t.SourceId)
                .Index(t => new { t.FoodId, t.NoteType }, name: "IX_FoodHealthNotes_Food_Type")
                .Index(t => t.LanguageId)
                .Index(t => t.SourceId);
            
            CreateTable(
                "dbo.Languages",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Code = c.String(nullable: false, maxLength: 10),
                        Name = c.String(nullable: false, maxLength: 100),
                        NativeName = c.String(nullable: false, maxLength: 100),
                        IsActive = c.Boolean(nullable: false),
                        SortOrder = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.Code, unique: true, name: "UX_Languages_Code");
            
            CreateTable(
                "dbo.Sources",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        ShortName = c.String(nullable: false, maxLength: 50),
                        Title = c.String(nullable: false, maxLength: 300),
                        Authors = c.String(maxLength: 500),
                        Organization = c.String(maxLength: 300),
                        SourceType = c.Int(nullable: false),
                        Edition = c.String(maxLength: 100),
                        PublicationYear = c.Int(),
                        Url = c.String(maxLength: 500),
                        Doi = c.String(maxLength: 200),
                        AccessedOnUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        Priority = c.Int(nullable: false),
                        IsActive = c.Boolean(nullable: false),
                        Notes = c.String(maxLength: 2000),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.ShortName, unique: true, name: "UX_Sources_ShortName");
            
            CreateTable(
                "dbo.FoodImages",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        FilePath = c.String(nullable: false, maxLength: 400),
                        ContentType = c.String(nullable: false, maxLength: 50),
                        FileSizeBytes = c.Int(nullable: false),
                        AltText = c.String(nullable: false, maxLength: 250),
                        Credit = c.String(maxLength: 250),
                        License = c.String(maxLength: 150),
                        SourceUrl = c.String(maxLength: 500),
                        IsPrimary = c.Boolean(nullable: false),
                        SortOrder = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .Index(t => t.FoodId)
                .Index(t => t.FilePath, unique: true, name: "UX_FoodImages_FilePath");
            
            CreateTable(
                "dbo.FoodNames",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        LanguageId = c.Int(nullable: false),
                        Name = c.String(nullable: false, maxLength: 200),
                        Transliteration = c.String(maxLength: 200),
                        IsPrimary = c.Boolean(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .ForeignKey("dbo.Languages", t => t.LanguageId)
                .Index(t => new { t.FoodId, t.LanguageId, t.Name }, unique: true, name: "UX_FoodNames_Food_Language_Name")
                .Index(t => t.Name, name: "IX_FoodNames_Name")
                .Index(t => t.Transliteration, name: "IX_FoodNames_Transliteration");
            
            CreateTable(
                "dbo.NutritionProfiles",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        FoodVarietyId = c.Int(),
                        SourceId = c.Int(nullable: false),
                        SourceReference = c.String(nullable: false, maxLength: 100),
                        PreparationState = c.Int(nullable: false),
                        VerificationStatus = c.Int(nullable: false),
                        IsPrimary = c.Boolean(nullable: false),
                        Notes = c.String(maxLength: 1000),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        VerifiedByUserId = c.String(maxLength: 128),
                        VerifiedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .ForeignKey("dbo.FoodVarieties", t => t.FoodVarietyId)
                .ForeignKey("dbo.Sources", t => t.SourceId)
                .Index(t => new { t.FoodId, t.VerificationStatus, t.IsPrimary }, name: "IX_NutritionProfiles_Food_Status_Primary")
                .Index(t => t.FoodVarietyId)
                .Index(t => t.SourceId);
            
            CreateTable(
                "dbo.FoodVarieties",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        Name = c.String(nullable: false, maxLength: 150),
                        Description = c.String(maxLength: 1000),
                        SortOrder = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .Index(t => new { t.FoodId, t.Name }, unique: true, name: "UX_FoodVarieties_Food_Name");
            
            CreateTable(
                "dbo.NutritionProfileHistory",
                c => new
                    {
                        Id = c.Long(nullable: false, identity: true),
                        NutritionProfileId = c.Int(nullable: false),
                        Action = c.Int(nullable: false),
                        StatusBefore = c.Int(nullable: false),
                        StatusAfter = c.Int(nullable: false),
                        UserId = c.String(nullable: false, maxLength: 128),
                        UserDisplayName = c.String(nullable: false, maxLength: 150),
                        OccurredAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        Note = c.String(maxLength: 1000),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.NutritionProfiles", t => t.NutritionProfileId)
                .Index(t => new { t.NutritionProfileId, t.OccurredAtUtc }, name: "IX_NutritionProfileHistory_Profile_Time");
            
            CreateTable(
                "dbo.NutrientValues",
                c => new
                    {
                        NutritionProfileId = c.Int(nullable: false),
                        NutrientId = c.Int(nullable: false),
                        Amount = c.Decimal(nullable: false, precision: 10, scale: 3),
                    })
                .PrimaryKey(t => new { t.NutritionProfileId, t.NutrientId })
                .ForeignKey("dbo.Nutrients", t => t.NutrientId)
                .ForeignKey("dbo.NutritionProfiles", t => t.NutritionProfileId, cascadeDelete: true)
                .Index(t => t.NutritionProfileId)
                .Index(t => new { t.NutrientId, t.Amount }, name: "IX_NutrientValues_Nutrient_Amount");
            
            CreateTable(
                "dbo.Nutrients",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Code = c.String(nullable: false, maxLength: 50),
                        Name = c.String(nullable: false, maxLength: 100),
                        Unit = c.String(nullable: false, maxLength: 10),
                        Group = c.Int(nullable: false),
                        SortOrder = c.Int(nullable: false),
                        IsCore = c.Boolean(nullable: false),
                        IsActive = c.Boolean(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.Code, unique: true, name: "UX_Nutrients_Code");
            
            CreateTable(
                "dbo.FoodReferences",
                c => new
                    {
                        FoodId = c.Int(nullable: false),
                        SourceId = c.Int(nullable: false),
                        Note = c.String(maxLength: 500),
                        SortOrder = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => new { t.FoodId, t.SourceId })
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .ForeignKey("dbo.Sources", t => t.SourceId)
                .Index(t => t.FoodId)
                .Index(t => t.SourceId);
            
            CreateTable(
                "dbo.FoodCategoryTranslations",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodCategoryId = c.Int(nullable: false),
                        LanguageId = c.Int(nullable: false),
                        Name = c.String(nullable: false, maxLength: 100),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.FoodCategories", t => t.FoodCategoryId, cascadeDelete: true)
                .ForeignKey("dbo.Languages", t => t.LanguageId)
                .Index(t => new { t.FoodCategoryId, t.LanguageId }, unique: true, name: "UX_FoodCategoryTranslations_Category_Language");
            
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.FoodCategoryTranslations", "LanguageId", "dbo.Languages");
            DropForeignKey("dbo.FoodCategoryTranslations", "FoodCategoryId", "dbo.FoodCategories");
            DropForeignKey("dbo.FoodReferences", "SourceId", "dbo.Sources");
            DropForeignKey("dbo.FoodReferences", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.NutrientValues", "NutritionProfileId", "dbo.NutritionProfiles");
            DropForeignKey("dbo.NutrientValues", "NutrientId", "dbo.Nutrients");
            DropForeignKey("dbo.NutritionProfiles", "SourceId", "dbo.Sources");
            DropForeignKey("dbo.NutritionProfileHistory", "NutritionProfileId", "dbo.NutritionProfiles");
            DropForeignKey("dbo.NutritionProfiles", "FoodVarietyId", "dbo.FoodVarieties");
            DropForeignKey("dbo.FoodVarieties", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.NutritionProfiles", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.FoodNames", "LanguageId", "dbo.Languages");
            DropForeignKey("dbo.FoodNames", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.FoodImages", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.FoodHealthNotes", "SourceId", "dbo.Sources");
            DropForeignKey("dbo.FoodHealthNotes", "LanguageId", "dbo.Languages");
            DropForeignKey("dbo.FoodHealthNotes", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.Foods", "FoodCategoryId", "dbo.FoodCategories");
            DropIndex("dbo.FoodCategoryTranslations", "UX_FoodCategoryTranslations_Category_Language");
            DropIndex("dbo.FoodReferences", new[] { "SourceId" });
            DropIndex("dbo.FoodReferences", new[] { "FoodId" });
            DropIndex("dbo.Nutrients", "UX_Nutrients_Code");
            DropIndex("dbo.NutrientValues", "IX_NutrientValues_Nutrient_Amount");
            DropIndex("dbo.NutrientValues", new[] { "NutritionProfileId" });
            DropIndex("dbo.NutritionProfileHistory", "IX_NutritionProfileHistory_Profile_Time");
            DropIndex("dbo.FoodVarieties", "UX_FoodVarieties_Food_Name");
            DropIndex("dbo.NutritionProfiles", new[] { "SourceId" });
            DropIndex("dbo.NutritionProfiles", new[] { "FoodVarietyId" });
            DropIndex("dbo.NutritionProfiles", "IX_NutritionProfiles_Food_Status_Primary");
            DropIndex("dbo.FoodNames", "IX_FoodNames_Transliteration");
            DropIndex("dbo.FoodNames", "IX_FoodNames_Name");
            DropIndex("dbo.FoodNames", "UX_FoodNames_Food_Language_Name");
            DropIndex("dbo.FoodImages", "UX_FoodImages_FilePath");
            DropIndex("dbo.FoodImages", new[] { "FoodId" });
            DropIndex("dbo.Sources", "UX_Sources_ShortName");
            DropIndex("dbo.Languages", "UX_Languages_Code");
            DropIndex("dbo.FoodHealthNotes", new[] { "SourceId" });
            DropIndex("dbo.FoodHealthNotes", new[] { "LanguageId" });
            DropIndex("dbo.FoodHealthNotes", "IX_FoodHealthNotes_Food_Type");
            DropIndex("dbo.Foods", "UX_Foods_Slug");
            DropIndex("dbo.Foods", "IX_Foods_Name");
            DropIndex("dbo.Foods", "IX_Foods_Status_Category");
            DropIndex("dbo.FoodCategories", "UX_FoodCategories_ImageFolder");
            DropIndex("dbo.FoodCategories", "UX_FoodCategories_Slug");
            DropIndex("dbo.FoodCategories", "UX_FoodCategories_Name");
            DropTable("dbo.FoodCategoryTranslations");
            DropTable("dbo.FoodReferences");
            DropTable("dbo.Nutrients");
            DropTable("dbo.NutrientValues");
            DropTable("dbo.NutritionProfileHistory");
            DropTable("dbo.FoodVarieties");
            DropTable("dbo.NutritionProfiles");
            DropTable("dbo.FoodNames");
            DropTable("dbo.FoodImages");
            DropTable("dbo.Sources");
            DropTable("dbo.Languages");
            DropTable("dbo.FoodHealthNotes");
            DropTable("dbo.Foods");
            DropTable("dbo.FoodCategories");
        }
    }
}
