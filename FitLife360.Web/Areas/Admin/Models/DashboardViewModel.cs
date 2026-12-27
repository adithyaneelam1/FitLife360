using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FitLife360.Core.Dashboard;
using FitLife360.Services.Admin;
using Newtonsoft.Json;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class DashboardViewModel
    {
        public DashboardViewModel(AdminDashboardSummary summary, IReadOnlyList<DailyCount> series, int rangeDays)
        {
            Summary = summary;
            Series = series;
            RangeDays = rangeDays;
            SeriesTotal = series.Sum(p => p.Count);
            SignupChangeText = DashboardCalculations.DescribeChange(summary.NewSignupsLast7Days, summary.NewSignupsPrevious7Days);

            // Embedded in a <script type="application/json"> block; EscapeHtml prevents "</script>" break-out.
            SeriesJson = JsonConvert.SerializeObject(
                series.Select(p => new
                {
                    label = p.DateUtc.ToString("dd MMM", CultureInfo.InvariantCulture),
                    count = p.Count
                }),
                new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeHtml });
        }

        public AdminDashboardSummary Summary { get; }

        public IReadOnlyList<DailyCount> Series { get; }

        public int RangeDays { get; }

        public IReadOnlyList<int> RangeOptions => DashboardCalculations.AllowedRanges;

        public int SeriesTotal { get; }

        public string SignupChangeText { get; }

        public string SeriesJson { get; }
    }
}
