namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddDietPlanner : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.DietPreferences",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Diet = c.Int(nullable: false),
                        Allergens = c.Int(nullable: false),
                        UserId = c.String(nullable: false, maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => t.UserId, unique: true, name: "UX_DietPreferences_UserId");
            
            CreateTable(
                "dbo.DietLeftOutFoods",
                c => new
                    {
                        DietPreferencesId = c.Int(nullable: false),
                        FoodId = c.Int(nullable: false),
                    })
                .PrimaryKey(t => new { t.DietPreferencesId, t.FoodId })
                .ForeignKey("dbo.DietPreferences", t => t.DietPreferencesId, cascadeDelete: true)
                .ForeignKey("dbo.Foods", t => t.FoodId)
                .Index(t => t.DietPreferencesId)
                .Index(t => t.FoodId);
            
            CreateTable(
                "dbo.FoodDietInfo",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        Origin = c.Int(nullable: false),
                        Allergens = c.Int(nullable: false),
                        Basis = c.String(nullable: false, maxLength: 500),
                        ConfirmedByUserId = c.String(nullable: false, maxLength: 128),
                        ConfirmedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId, cascadeDelete: true)
                .Index(t => t.FoodId, unique: true, name: "UX_FoodDietInfo_FoodId");
            
            CreateTable(
                "dbo.MealPlanItems",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        MealPlanId = c.Int(nullable: false),
                        Day = c.Int(nullable: false),
                        Meal = c.Int(nullable: false),
                        FoodId = c.Int(nullable: false),
                        FoodName = c.String(nullable: false, maxLength: 200),
                        PreparationState = c.Int(nullable: false),
                        Grams = c.Decimal(nullable: false, precision: 6, scale: 1),
                        CaloriesPer100g = c.Decimal(precision: 10, scale: 3),
                        ProteinPer100g = c.Decimal(precision: 10, scale: 3),
                        CarbohydratePer100g = c.Decimal(precision: 10, scale: 3),
                        FatPer100g = c.Decimal(precision: 10, scale: 3),
                        Source = c.Int(nullable: false),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId)
                .ForeignKey("dbo.MealPlans", t => t.MealPlanId, cascadeDelete: true)
                .Index(t => t.MealPlanId)
                .Index(t => t.FoodId);
            
            CreateTable(
                "dbo.MealPlans",
                c => new
                    {
                        Id = c.Int(nullable: false, identity: true),
                        Name = c.String(nullable: false, maxLength: 100),
                        StartsOn = c.DateTime(nullable: false, storeType: "date"),
                        Days = c.Int(nullable: false),
                        DailyCalories = c.Int(nullable: false),
                        DailyProteinGrams = c.Int(),
                        DailyCarbohydrateGrams = c.Int(),
                        DailyFatGrams = c.Int(),
                        UserId = c.String(nullable: false, maxLength: 128),
                        RowVersion = c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"),
                        CreatedAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        UpdatedAtUtc = c.DateTime(precision: 7, storeType: "datetime2"),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => new { t.UserId, t.StartsOn }, name: "IX_MealPlans_User_StartsOn");
            
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.MealPlanItems", "MealPlanId", "dbo.MealPlans");
            DropForeignKey("dbo.MealPlanItems", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.FoodDietInfo", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.DietLeftOutFoods", "FoodId", "dbo.Foods");
            DropForeignKey("dbo.DietLeftOutFoods", "DietPreferencesId", "dbo.DietPreferences");
            DropIndex("dbo.MealPlans", "IX_MealPlans_User_StartsOn");
            DropIndex("dbo.MealPlanItems", new[] { "FoodId" });
            DropIndex("dbo.MealPlanItems", new[] { "MealPlanId" });
            DropIndex("dbo.FoodDietInfo", "UX_FoodDietInfo_FoodId");
            DropIndex("dbo.DietLeftOutFoods", new[] { "FoodId" });
            DropIndex("dbo.DietLeftOutFoods", new[] { "DietPreferencesId" });
            DropIndex("dbo.DietPreferences", "UX_DietPreferences_UserId");
            DropTable("dbo.MealPlans");
            DropTable("dbo.MealPlanItems");
            DropTable("dbo.FoodDietInfo");
            DropTable("dbo.DietLeftOutFoods");
            DropTable("dbo.DietPreferences");
        }
    }
}
