namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddWellnessModule : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.WellnessContents",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Type = c.Int(nullable: false),
                        Title = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Summary = c.String(nullable: false, maxLength: 300),
                        Body = c.String(nullable: false),
                        SafetyNotes = c.String(maxLength: 2000),
                        Sources = c.String(maxLength: 2000),
                        MediaUrl = c.String(maxLength: 500),
                        DurationMinutes = c.Int(),
                        InhaleSeconds = c.Int(),
                        HoldSeconds = c.Int(),
                        ExhaleSeconds = c.Int(),
                        HoldAfterExhaleSeconds = c.Int(),
                        Rounds = c.Int(),
                        IsPublished = c.Boolean(nullable: false),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => new { t.Type, t.Title }, unique: true, name: "UX_WellnessContents_Type_Title")
                .Index(t => t.Slug, unique: true, name: "UX_WellnessContents_Slug");
            
            CreateTable(
                "dbo.YogaBookings",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        YogaClassId = c.Int(nullable: false),
                        MemberUserId = c.String(nullable: false, maxLength: 128),
                        Status = c.Int(nullable: false),
                        AgreedPrice = c.Decimal(nullable: false, precision: 10, scale: 2),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.YogaClasses", t => t.YogaClassId)
                .Index(t => new { t.YogaClassId, t.MemberUserId }, unique: true, name: "UX_YogaBookings_Class_Member")
                .Index(t => t.MemberUserId, name: "IX_YogaBookings_MemberUserId");
            
            CreateTable(
                "dbo.YogaClasses",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        TrainerId = c.Int(nullable: false),
                        Title = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Description = c.String(nullable: false, maxLength: 4000),
                        Style = c.Int(nullable: false),
                        Difficulty = c.Int(nullable: false),
                        StartsAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        DurationMinutes = c.Int(nullable: false),
                        Capacity = c.Int(nullable: false),
                        Price = c.Decimal(nullable: false, precision: 10, scale: 2),
                        IsOnline = c.Boolean(nullable: false),
                        Location = c.String(maxLength: 250),
                        MeetingUrl = c.String(maxLength: 500),
                        Status = c.Int(nullable: false),
                        CancelReason = c.String(maxLength: 500),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Trainers", t => t.TrainerId)
                .Index(t => t.TrainerId)
                .Index(t => t.Slug, unique: true, name: "UX_YogaClasses_Slug")
                .Index(t => new { t.Status, t.StartsAtUtc }, name: "IX_YogaClasses_Status_StartsAtUtc");
            
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.YogaBookings", "YogaClassId", "dbo.YogaClasses");
            DropForeignKey("dbo.YogaClasses", "TrainerId", "dbo.Trainers");
            DropIndex("dbo.YogaClasses", "IX_YogaClasses_Status_StartsAtUtc");
            DropIndex("dbo.YogaClasses", "UX_YogaClasses_Slug");
            DropIndex("dbo.YogaClasses", new[] { "TrainerId" });
            DropIndex("dbo.YogaBookings", "IX_YogaBookings_MemberUserId");
            DropIndex("dbo.YogaBookings", "UX_YogaBookings_Class_Member");
            DropIndex("dbo.WellnessContents", "UX_WellnessContents_Slug");
            DropIndex("dbo.WellnessContents", "UX_WellnessContents_Type_Title");
            DropTable("dbo.YogaClasses");
            DropTable("dbo.YogaBookings");
            DropTable("dbo.WellnessContents");
        }
    }
}
