using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FitLife360.Core.Dashboard;

namespace FitLife360.Core.Interfaces
{
    public interface IAdminDashboardService
    {
        Task<AdminDashboardSummary> GetSummaryAsync(DateTime utcNow);

        /// <summary>One entry per UTC day (oldest first) for the last <paramref name="days"/> days, zero-filled.</summary>
        Task<IReadOnlyList<DailyCount>> GetDailySignupsAsync(int days, DateTime utcNow);
    }
}
