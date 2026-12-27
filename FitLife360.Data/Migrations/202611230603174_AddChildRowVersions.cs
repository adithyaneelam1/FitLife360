namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddChildRowVersions : DbMigration
    {
        public override void Up()
        {
            AddColumn("dbo.FoodImages", "RowVersion", c => c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"));
            AddColumn("dbo.FoodNames", "RowVersion", c => c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"));
            AddColumn("dbo.FoodVarieties", "RowVersion", c => c.Binary(nullable: false, fixedLength: true, timestamp: true, storeType: "rowversion"));
        }
        
        public override void Down()
        {
            DropColumn("dbo.FoodVarieties", "RowVersion");
            DropColumn("dbo.FoodNames", "RowVersion");
            DropColumn("dbo.FoodImages", "RowVersion");
        }
    }
}
