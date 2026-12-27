using System;
using System.Linq;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;

namespace FitLife360.Services.Accounts
{
    /// <summary>Account decisions that need no database.</summary>
    public static class AccountRules
    {
        public const int PageSize = 20;

        public const int ReasonMaxLength = 300;

        public static readonly TimeSpan ResetLinkLifetime = TimeSpan.FromHours(4);

        /// <summary>Lock end for "until unlocked".</summary>
        public static readonly DateTime IndefiniteLockEndUtc = new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        public static DateTime? LockEndUtc(LockDuration duration, DateTime utcNow)
        {
            switch (duration)
            {
                case LockDuration.OneHour: return utcNow.AddHours(1);
                case LockDuration.OneDay: return utcNow.AddDays(1);
                case LockDuration.SevenDays: return utcNow.AddDays(7);
                case LockDuration.UntilUnlocked: return IndefiniteLockEndUtc;
                default: return null;
            }
        }

        /// <summary>The role's stored spelling, or null when the application has no such role.</summary>
        public static string KnownRole(string role)
        {
            return RoleNames.All.FirstOrDefault(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Refuses anything that would take away the last usable Admin access, and anything Admins
        /// would do to their own access by mistake.
        /// </summary>
        /// <param name="action">For the message: "deactivate", "lock", "remove Admin access from".</param>
        /// <param name="otherUsableAdmins">Admins besides the target who are active and not locked.</param>
        public static OperationResult CheckAccessLoss(bool targetIsAdmin, bool targetIsActor, int otherUsableAdmins, string action)
        {
            if (targetIsAdmin && otherUsableAdmins < 1)
            {
                return OperationResult.Conflict("This is the last active Admin. Give Admin access to another person first.");
            }

            return targetIsActor
                ? OperationResult.Conflict("You can't " + action + " your own account. Ask another Admin to do it.")
                : OperationResult.Success();
        }
    }
}
