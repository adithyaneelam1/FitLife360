namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddFitnessModule : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.Exercises",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Name = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Instructions = c.String(nullable: false, maxLength: 4000),
                        SafetyNotes = c.String(maxLength: 2000),
                        PrimaryMuscleGroup = c.Int(nullable: false),
                        Equipment = c.Int(nullable: false),
                        Difficulty = c.Int(nullable: false),
                        VideoUrl = c.String(maxLength: 500),
                        IsPublished = c.Boolean(nullable: false),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.Name, unique: true, name: "UX_Exercises_Name")
                .Index(t => t.Slug, unique: true, name: "UX_Exercises_Slug")
                .Index(t => new { t.IsPublished, t.PrimaryMuscleGroup }, name: "IX_Exercises_Published_Muscle");
            
            CreateTable(
                "dbo.WorkoutPlanExercises",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        WorkoutPlanId = c.Int(nullable: false),
                        ExerciseId = c.Int(nullable: false),
                        DayNumber = c.Int(nullable: false),
                        SortOrder = c.Int(nullable: false),
                        Sets = c.Int(nullable: false),
                        Reps = c.String(maxLength: 30),
                        DurationSeconds = c.Int(),
                        RestSeconds = c.Int(),
                        Notes = c.String(maxLength: 500),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Exercises", t => t.ExerciseId)
                .ForeignKey("dbo.WorkoutPlans", t => t.WorkoutPlanId, cascadeDelete: true)
                .Index(t => new { t.WorkoutPlanId, t.DayNumber, t.SortOrder }, unique: true, name: "UX_WorkoutPlanExercises_Plan_Day_Order")
                .Index(t => t.ExerciseId);
            
            CreateTable(
                "dbo.WorkoutPlans",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        TrainerId = c.Int(),
                        Name = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Description = c.String(maxLength: 4000),
                        Goal = c.Int(nullable: false),
                        Difficulty = c.Int(nullable: false),
                        DurationWeeks = c.Int(nullable: false),
                        DaysPerWeek = c.Int(nullable: false),
                        IsPublished = c.Boolean(nullable: false),
                        CreatedByUserId = c.String(maxLength: 128),
                        UpdatedByUserId = c.String(maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Trainers", t => t.TrainerId)
                .Index(t => t.TrainerId)
                .Index(t => t.Slug, unique: true, name: "UX_WorkoutPlans_Slug")
                .Index(t => new { t.IsPublished, t.Goal }, name: "IX_WorkoutPlans_Published_Goal");
            
            CreateTable(
                "dbo.Trainers",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        UserId = c.String(nullable: false, maxLength: 128),
                        GymId = c.Int(),
                        DisplayName = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Bio = c.String(maxLength: 4000),
                        Specialties = c.String(maxLength: 500),
                        Certifications = c.String(maxLength: 1000),
                        YearsOfExperience = c.Int(),
                        City = c.String(maxLength: 100),
                        Status = c.Int(nullable: false),
                        ReviewNote = c.String(maxLength: 500),
                        ReviewedByUserId = c.String(maxLength: 128),
                        ReviewedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Gyms", t => t.GymId)
                .Index(t => t.UserId, unique: true, name: "UX_Trainers_User")
                .Index(t => t.GymId)
                .Index(t => t.Slug, unique: true, name: "UX_Trainers_Slug")
                .Index(t => new { t.Status, t.City }, name: "IX_Trainers_Status_City");
            
            CreateTable(
                "dbo.Gyms",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        OwnerUserId = c.String(nullable: false, maxLength: 128),
                        Name = c.String(nullable: false, maxLength: 150),
                        Slug = c.String(nullable: false, maxLength: 180),
                        Description = c.String(maxLength: 4000),
                        AddressLine = c.String(nullable: false, maxLength: 250),
                        City = c.String(nullable: false, maxLength: 100),
                        State = c.String(nullable: false, maxLength: 100),
                        PostalCode = c.String(maxLength: 20),
                        Phone = c.String(maxLength: 30),
                        Email = c.String(maxLength: 256),
                        WebsiteUrl = c.String(maxLength: 500),
                        OpeningHours = c.String(maxLength: 500),
                        Status = c.Int(nullable: false),
                        ReviewNote = c.String(maxLength: 500),
                        ReviewedByUserId = c.String(maxLength: 128),
                        ReviewedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.OwnerUserId, name: "IX_Gyms_Owner")
                .Index(t => t.Slug, unique: true, name: "UX_Gyms_Slug")
                .Index(t => new { t.Status, t.City }, name: "IX_Gyms_Status_City");
            
            CreateTable(
                "dbo.GymMembershipPlans",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        GymId = c.Int(nullable: false),
                        Name = c.String(nullable: false, maxLength: 100),
                        Description = c.String(maxLength: 1000),
                        DurationMonths = c.Int(nullable: false),
                        Price = c.Decimal(nullable: false, precision: 10, scale: 2),
                        IsActive = c.Boolean(nullable: false),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Gyms", t => t.GymId, cascadeDelete: true)
                .Index(t => new { t.GymId, t.Name }, unique: true, name: "UX_GymMembershipPlans_Gym_Name");
            
            CreateTable(
                "dbo.GymMemberships",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        GymMembershipPlanId = c.Int(nullable: false),
                        MemberUserId = c.String(nullable: false, maxLength: 128),
                        Status = c.Int(nullable: false),
                        StartsOn = c.DateTime(storeType: "date"),
                        EndsOn = c.DateTime(storeType: "date"),
                        AgreedPrice = c.Decimal(nullable: false, precision: 10, scale: 2),
                        Note = c.String(maxLength: 500),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.GymMembershipPlans", t => t.GymMembershipPlanId)
                .Index(t => new { t.GymMembershipPlanId, t.Status }, name: "IX_GymMemberships_Plan_Status")
                .Index(t => new { t.MemberUserId, t.Status }, name: "IX_GymMemberships_Member_Status");
            
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.WorkoutPlanExercises", "WorkoutPlanId", "dbo.WorkoutPlans");
            DropForeignKey("dbo.WorkoutPlans", "TrainerId", "dbo.Trainers");
            DropForeignKey("dbo.Trainers", "GymId", "dbo.Gyms");
            DropForeignKey("dbo.GymMemberships", "GymMembershipPlanId", "dbo.GymMembershipPlans");
            DropForeignKey("dbo.GymMembershipPlans", "GymId", "dbo.Gyms");
            DropForeignKey("dbo.WorkoutPlanExercises", "ExerciseId", "dbo.Exercises");
            DropIndex("dbo.GymMemberships", "IX_GymMemberships_Member_Status");
            DropIndex("dbo.GymMemberships", "IX_GymMemberships_Plan_Status");
            DropIndex("dbo.GymMembershipPlans", "UX_GymMembershipPlans_Gym_Name");
            DropIndex("dbo.Gyms", "IX_Gyms_Status_City");
            DropIndex("dbo.Gyms", "UX_Gyms_Slug");
            DropIndex("dbo.Gyms", "IX_Gyms_Owner");
            DropIndex("dbo.Trainers", "IX_Trainers_Status_City");
            DropIndex("dbo.Trainers", "UX_Trainers_Slug");
            DropIndex("dbo.Trainers", new[] { "GymId" });
            DropIndex("dbo.Trainers", "UX_Trainers_User");
            DropIndex("dbo.WorkoutPlans", "IX_WorkoutPlans_Published_Goal");
            DropIndex("dbo.WorkoutPlans", "UX_WorkoutPlans_Slug");
            DropIndex("dbo.WorkoutPlans", new[] { "TrainerId" });
            DropIndex("dbo.WorkoutPlanExercises", new[] { "ExerciseId" });
            DropIndex("dbo.WorkoutPlanExercises", "UX_WorkoutPlanExercises_Plan_Day_Order");
            DropIndex("dbo.Exercises", "IX_Exercises_Published_Muscle");
            DropIndex("dbo.Exercises", "UX_Exercises_Slug");
            DropIndex("dbo.Exercises", "UX_Exercises_Name");
            DropTable("dbo.GymMemberships");
            DropTable("dbo.GymMembershipPlans");
            DropTable("dbo.Gyms");
            DropTable("dbo.Trainers");
            DropTable("dbo.WorkoutPlans");
            DropTable("dbo.WorkoutPlanExercises");
            DropTable("dbo.Exercises");
        }
    }
}
