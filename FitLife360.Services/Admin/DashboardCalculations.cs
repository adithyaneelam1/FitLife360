using System;
using System.Collections.Generic;
using System.Globalization;
using FitLife360.Core.Dashboard;
using FitLife360.Core.Enums;

namespace FitLife360.Services.Admin
{
    /// <summary>
    /// Pure, database-free dashboard rules (unit tested).
    /// </summary>
    public static class DashboardCalculations
    {
        public const int DefaultRangeDays = 30;

        public static readonly IReadOnlyList<int> AllowedRanges = new[] { 7, 30, 90 };

        public static int NormalizeRange(int? days)
        {
            if (days.HasValue)
            {
                foreach (var allowed in AllowedRanges)
                {
                    if (allowed == days.Value)
                    {
                        return allowed;
                    }
                }
            }

            return DefaultRangeDays;
        }

        /// <summary>Mirrors ASP.NET Identity's lockout rule, plus FitLife360's IsActive flag.</summary>
        public static AccountStatus DetermineStatus(bool isActive, bool lockoutEnabled, DateTime? lockoutEndUtc, DateTime utcNow)
        {
            if (!isActive)
            {
                return AccountStatus.Inactive;
            }

            if (lockoutEnabled && lockoutEndUtc.HasValue && lockoutEndUtc.Value > utcNow)
            {
                return AccountStatus.LockedOut;
            }

            return AccountStatus.Active;
        }

        public static int Percent(int part, int total)
        {
            if (total <= 0 || part <= 0)
            {
                return 0;
            }

            return (int)Math.Round(part * 100.0 / total, MidpointRounding.AwayFromZero);
        }

        /// <summary>Human-readable week-over-week change; never invents a percentage when there is no baseline.</summary>
        public static string DescribeChange(int current, int previous)
        {
            if (previous == 0)
            {
                return current == 0 ? "No sign-ups in either period" : "None in the previous 7 days";
            }

            var change = (int)Math.Round((current - previous) * 100.0 / previous, MidpointRounding.AwayFromZero);
            if (change == 0)
            {
                return "No change vs. previous 7 days";
            }

            var sign = change > 0 ? "+" : "−";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}% vs. previous 7 days", sign, Math.Abs(change));
        }

        /// <summary>Builds a continuous oldest-first daily series, filling days without sign-ups with zero.</summary>
        public static IReadOnlyList<DailyCount> FillDailySeries(IDictionary<DateTime, int> countsByDay, DateTime firstDayUtc, int days)
        {
            var series = new List<DailyCount>(days);
            for (var i = 0; i < days; i++)
            {
                var day = firstDayUtc.Date.AddDays(i);
                countsByDay.TryGetValue(day, out var count);
                series.Add(new DailyCount { DateUtc = day, Count = count });
            }

            return series;
        }

        public static string Initials(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return "?";
            }

            var parts = fullName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var first = char.ToUpperInvariant(parts[0][0]);
            return parts.Length > 1
                ? string.Concat(first, char.ToUpperInvariant(parts[parts.Length - 1][0]))
                : first.ToString();
        }
    }
}
