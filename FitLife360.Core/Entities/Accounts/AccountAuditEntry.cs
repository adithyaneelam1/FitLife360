using System;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Accounts
{
    /// <summary>
    /// Append-only record of an administrative change to an account. Never holds passwords or reset
    /// links. User ids have no foreign key: the record outlives the accounts.
    /// </summary>
    public class AccountAuditEntry
    {
        public long Id { get; set; }

        public AccountAuditAction Action { get; set; }

        /// <summary>The account that was changed.</summary>
        public string TargetUserId { get; set; }

        public string TargetDisplayName { get; set; }

        /// <summary>Who did it: an Admin, or the person themselves when they set a new password.</summary>
        public string ActorUserId { get; set; }

        public string ActorDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; }

        public string Details { get; set; }
    }
}
