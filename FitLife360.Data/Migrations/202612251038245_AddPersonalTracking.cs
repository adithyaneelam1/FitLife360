namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddPersonalTracking : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.FoodLogEntries",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        FoodName = c.String(nullable: false, maxLength: 200),
                        Meal = c.Int(nullable: false),
                        Grams = c.Decimal(nullable: false, precision: 6, scale: 1),
                        CaloriesPer100g = c.Decimal(precision: 10, scale: 3),
                        ProteinPer100g = c.Decimal(precision: 10, scale: 3),
                        CarbohydratePer100g = c.Decimal(precision: 10, scale: 3),
                        FatPer100g = c.Decimal(precision: 10, scale: 3),
                        UserId = c.String(nullable: false, maxLength: 128),
                        LoggedOn = c.DateTime(nullable: false, storeType: "date"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId)
                .Index(t => t.FoodId)
                .Index(t => new { t.UserId, t.LoggedOn }, name: "IX_FoodLogEntries_User_Date");
            
            CreateTable(
                "dbo.TrackingProfiles",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(nullable: false, maxLength: 128),
                        HeightCm = c.Decimal(precision: 4, scale: 1),
                        TargetWeightKg = c.Decimal(precision: 5, scale: 2),
                        StartWeightKg = c.Decimal(precision: 5, scale: 2),
                        DailyCalories = c.Int(),
                        DailyProteinGrams = c.Int(),
                        DailyWaterMl = c.Int(),
                        WeeklyWorkoutDays = c.Int(),
                        WeeklyWorkoutMinutes = c.Int(),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.UserId, unique: true, name: "UX_TrackingProfiles_UserId");
            
            CreateTable(
                "dbo.WaterEntries",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        AmountMl = c.Int(nullable: false),
                        UserId = c.String(nullable: false, maxLength: 128),
                        LoggedOn = c.DateTime(nullable: false, storeType: "date"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => new { t.UserId, t.LoggedOn }, name: "IX_WaterEntries_User_Date");
            
            CreateTable(
                "dbo.WeightEntries",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        WeightKg = c.Decimal(nullable: false, precision: 5, scale: 2),
                        UserId = c.String(nullable: false, maxLength: 128),
                        LoggedOn = c.DateTime(nullable: false, storeType: "date"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => new { t.UserId, t.LoggedOn }, unique: true, name: "UX_WeightEntries_User_Date");
            
            CreateTable(
                "dbo.WorkoutLogs",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        WorkoutPlanId = c.Int(),
                        PlanName = c.String(maxLength: 150),
                        ExerciseId = c.Int(),
                        ExerciseName = c.String(maxLength: 150),
                        Name = c.String(maxLength: 150),
                        DurationMinutes = c.Int(nullable: false),
                        Notes = c.String(maxLength: 1000),
                        UserId = c.String(nullable: false, maxLength: 128),
                        LoggedOn = c.DateTime(nullable: false, storeType: "date"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.WorkoutPlanId)
                .Index(t => t.ExerciseId)
                .Index(t => new { t.UserId, t.LoggedOn }, name: "IX_WorkoutLogs_User_Date");

            // Edited by hand: EF6 cannot scaffold ON DELETE SET NULL. Private logs keep their copied
            // names and must not stop a plan or exercise from being deleted.
            Sql("ALTER TABLE dbo.WorkoutLogs ADD CONSTRAINT [FK_dbo.WorkoutLogs_dbo.WorkoutPlans_WorkoutPlanId] FOREIGN KEY (WorkoutPlanId) REFERENCES dbo.WorkoutPlans (Id) ON DELETE SET NULL");
            Sql("ALTER TABLE dbo.WorkoutLogs ADD CONSTRAINT [FK_dbo.WorkoutLogs_dbo.Exercises_ExerciseId] FOREIGN KEY (ExerciseId) REFERENCES dbo.Exercises (Id) ON DELETE SET NULL");
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.WorkoutLogs", "WorkoutPlanId", "dbo.WorkoutPlans");
            DropForeignKey("dbo.WorkoutLogs", "ExerciseId", "dbo.Exercises");
            DropForeignKey("dbo.FoodLogEntries", "FoodId", "dbo.Foods");
            DropIndex("dbo.WorkoutLogs", "IX_WorkoutLogs_User_Date");
            DropIndex("dbo.WorkoutLogs", new[] { "ExerciseId" });
            DropIndex("dbo.WorkoutLogs", new[] { "WorkoutPlanId" });
            DropIndex("dbo.WeightEntries", "UX_WeightEntries_User_Date");
            DropIndex("dbo.WaterEntries", "IX_WaterEntries_User_Date");
            DropIndex("dbo.TrackingProfiles", "UX_TrackingProfiles_UserId");
            DropIndex("dbo.FoodLogEntries", "IX_FoodLogEntries_User_Date");
            DropIndex("dbo.FoodLogEntries", new[] { "FoodId" });
            DropTable("dbo.WorkoutLogs");
            DropTable("dbo.WeightEntries");
            DropTable("dbo.WaterEntries");
            DropTable("dbo.TrackingProfiles");
            DropTable("dbo.FoodLogEntries");
        }
    }
}
