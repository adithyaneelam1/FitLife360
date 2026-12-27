namespace FitLife360.Data.Migrations
{
    using System;
    using System.Data.Entity.Migrations;
    
    public partial class AddAccountAuditLog : DbMigration
    {
        public override void Up()
        {
            CreateTable(
                "dbo.AccountAuditLog",
                c => new
                    {
                        Id = c.Long(nullable: false, identity: true),
                        Action = c.Int(nullable: false),
                        TargetUserId = c.String(nullable: false, maxLength: 128),
                        TargetDisplayName = c.String(nullable: false, maxLength: 150),
                        ActorUserId = c.String(nullable: false, maxLength: 128),
                        ActorDisplayName = c.String(nullable: false, maxLength: 150),
                        OccurredAtUtc = c.DateTime(nullable: false, precision: 7, storeType: "datetime2"),
                        Details = c.String(maxLength: 1000),
                    })
                .PrimaryKey(t => t.Id)
                .Index(t => new { t.TargetUserId, t.OccurredAtUtc }, name: "IX_AccountAuditLog_Target_Time")
                .Index(t => t.OccurredAtUtc, name: "IX_AccountAuditLog_Time");
            
        }
        
        public override void Down()
        {
            DropIndex("dbo.AccountAuditLog", "IX_AccountAuditLog_Time");
            DropIndex("dbo.AccountAuditLog", "IX_AccountAuditLog_Target_Time");
            DropTable("dbo.AccountAuditLog");
        }
    }
}
