using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Dashboard
{
    /// <summary>
    /// Admin dashboard figures. Every value is computed from the database at request time.
    /// </summary>
    public class AdminDashboardSummary
    {
        public int TotalUsers { get; set; }

        public int NewSignupsLast7Days { get; set; }

        public int NewSignupsPrevious7Days { get; set; }

        public int ActiveAccounts { get; set; }

        /// <summary>Accounts that are deactivated or currently locked out.</summary>
        public int NeedsAttention { get; set; }

        public IReadOnlyList<RoleCount> RoleCounts { get; set; } = new List<RoleCount>();

        public IReadOnlyList<RecentUser> RecentUsers { get; set; } = new List<RecentUser>();
    }

    public class RoleCount
    {
        public string RoleName { get; set; }

        public int Count { get; set; }

        /// <summary>Share of all users, 0–100.</summary>
        public int Percent { get; set; }
    }

    public class RecentUser
    {
        public string FullName { get; set; }

        public string Email { get; set; }

        public string Roles { get; set; }

        public DateTime JoinedUtc { get; set; }

        public AccountStatus Status { get; set; }
    }

    public class DailyCount
    {
        public DateTime DateUtc { get; set; }

        public int Count { get; set; }
    }
}
