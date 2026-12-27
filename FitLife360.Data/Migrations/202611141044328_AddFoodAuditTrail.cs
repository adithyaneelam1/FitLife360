namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddFoodAuditTrail : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.FoodAuditLog",
                c => new
                    {
                        Id = c.Long(nullable: false, identity: true),
                        FoodId = c.Int(nullable: false),
                        Action = c.Int(nullable: false),
                        UserId = c.String(nullable: false, maxLength: 128),
                        UserDisplayName = c.String(nullable: false, maxLength: 150),
                        OccurredAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        Details = c.String(maxLength: 1000),
                    })
                .PrimaryKey(t => t.Id)
                .ForeignKey("dbo.Foods", t => t.FoodId)
                .Index(t => new { t.FoodId, t.OccurredAtUtc }, name: "IX_FoodAuditLog_Food_Time");
            
            AddColumn("dbo.FoodHealthNotes", "CreatedByUserId", c => c.String(maxLength: 128));
            AddColumn("dbo.FoodHealthNotes", "UpdatedByUserId", c => c.String(maxLength: 128));
        }
        
        public override void Down()
        {
            DropForeignKey("dbo.FoodAuditLog", "FoodId", "dbo.Foods");
            DropIndex("dbo.FoodAuditLog", "IX_FoodAuditLog_Food_Time");
            DropColumn("dbo.FoodHealthNotes", "UpdatedByUserId");
            DropColumn("dbo.FoodHealthNotes", "CreatedByUserId");
            DropTable("dbo.FoodAuditLog");
        }
    }
}
