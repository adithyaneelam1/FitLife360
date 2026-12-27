using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Common.Constants;
using FitLife360.Core.Dashboard;
using FitLife360.Core.Interfaces;
using FitLife360.Data;

namespace FitLife360.Services.Admin
{
    /// <summary>
    /// Read-only dashboard queries against the Identity tables. No caching, no sample data.
    /// </summary>
    public class AdminDashboardService : IAdminDashboardService
    {
        private const int RecentUserCount = 5;

        private readonly FitLife360DbContext _db;

        public AdminDashboardService(FitLife360DbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<AdminDashboardSummary> GetSummaryAsync(DateTime utcNow)
        {
            var since7 = utcNow.AddDays(-7);
            var since14 = utcNow.AddDays(-14);
            var users = _db.Users.AsNoTracking();

            var summary = new AdminDashboardSummary
            {
                TotalUsers = await users.CountAsync(),
                NewSignupsLast7Days = await users.CountAsync(u => u.CreatedAtUtc >= since7),
                NewSignupsPrevious7Days = await users.CountAsync(u => u.CreatedAtUtc >= since14 && u.CreatedAtUtc < since7),
                ActiveAccounts = await users.CountAsync(u => u.IsActive),
                NeedsAttention = await users.CountAsync(u =>
                    !u.IsActive ||
                    (u.LockoutEnabled && u.LockoutEndDateUtc != null && u.LockoutEndDateUtc > utcNow))
            };

            var roles = await _db.Roles.AsNoTracking()
                .Select(r => new { r.Id, r.Name, Count = r.Users.Count() })
                .ToListAsync();

            // Display order follows the concept: Member, Trainer, Admin; any other role afterwards.
            var preferredOrder = new[] { RoleNames.Member, RoleNames.Trainer, RoleNames.Admin };
            summary.RoleCounts = roles
                .OrderBy(r => Array.IndexOf(preferredOrder, r.Name) < 0 ? int.MaxValue : Array.IndexOf(preferredOrder, r.Name))
                .ThenBy(r => r.Name)
                .Select(r => new RoleCount
                {
                    RoleName = r.Name,
                    Count = r.Count,
                    Percent = DashboardCalculations.Percent(r.Count, summary.TotalUsers)
                })
                .ToList();

            var roleNamesById = roles.ToDictionary(r => r.Id, r => r.Name);

            var recent = await users
                .OrderByDescending(u => u.CreatedAtUtc)
                .Take(RecentUserCount)
                .Select(u => new
                {
                    u.FirstName,
                    u.LastName,
                    u.Email,
                    u.CreatedAtUtc,
                    u.IsActive,
                    u.LockoutEnabled,
                    u.LockoutEndDateUtc,
                    RoleIds = u.Roles.Select(ur => ur.RoleId)
                })
                .ToListAsync();

            summary.RecentUsers = recent.Select(u => new RecentUser
            {
                FullName = (u.FirstName + " " + u.LastName).Trim(),
                Email = u.Email,
                Roles = string.Join(", ", u.RoleIds
                    .Where(roleNamesById.ContainsKey)
                    .Select(id => roleNamesById[id])
                    .OrderBy(n => n)),
                JoinedUtc = u.CreatedAtUtc,
                Status = DashboardCalculations.DetermineStatus(u.IsActive, u.LockoutEnabled, u.LockoutEndDateUtc, utcNow)
            }).ToList();

            return summary;
        }

        public async Task<IReadOnlyList<DailyCount>> GetDailySignupsAsync(int days, DateTime utcNow)
        {
            days = DashboardCalculations.NormalizeRange(days);
            var firstDay = utcNow.Date.AddDays(-(days - 1));

            var grouped = await _db.Users.AsNoTracking()
                .Where(u => u.CreatedAtUtc >= firstDay)
                .GroupBy(u => DbFunctions.TruncateTime(u.CreatedAtUtc))
                .Select(g => new { Day = g.Key, Count = g.Count() })
                .ToListAsync();

            var countsByDay = grouped
                .Where(g => g.Day.HasValue)
                .ToDictionary(g => g.Day.Value.Date, g => g.Count);

            return DashboardCalculations.FillDailySeries(countsByDay, firstDay, days);
        }
    }
}
