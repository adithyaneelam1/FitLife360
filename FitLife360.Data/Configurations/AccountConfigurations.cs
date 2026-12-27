using System.Data.Entity.ModelConfiguration;
using FitLife360.Core.Entities.Accounts;

namespace FitLife360.Data.Configurations
{
    internal sealed class AccountAuditEntryConfiguration : EntityTypeConfiguration<AccountAuditEntry>
    {
        public AccountAuditEntryConfiguration()
        {
            ToTable("AccountAuditLog");
            Property(e => e.TargetUserId).IsRequired().HasMaxLength(128);
            Property(e => e.TargetDisplayName).IsRequired().HasMaxLength(150);
            Property(e => e.ActorUserId).IsRequired().HasMaxLength(128);
            Property(e => e.ActorDisplayName).IsRequired().HasMaxLength(150);
            Property(e => e.Details).HasMaxLength(1000);

            // No foreign keys: the audit trail stays when an account is deleted.
            HasIndex(e => new { e.TargetUserId, e.OccurredAtUtc }).HasName("IX_AccountAuditLog_Target_Time");
            HasIndex(e => e.OccurredAtUtc).HasName("IX_AccountAuditLog_Time");
        }
    }
}
