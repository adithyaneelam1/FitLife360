using System;
using FitLife360.Services.Fitness;

namespace FitLife360.Services.Tracking
{
    public static class TrackingRules
    {
        public const int MaxWaterPerDayMl = 10000;

        private const int MaxYearsBack = 5;

        /// <summary>Today in India, like the rest of the site.</summary>
        public static DateTime Today => MembershipRules.Today;

        /// <summary>Null when something may be recorded for this day.</summary>
        public static string DateError(DateTime date, DateTime today)
        {
            if (date.Date > today)
            {
                return "The date cannot be in the future.";
            }

            return date.Date < today.AddYears(-MaxYearsBack) ? "The date can be at most " + MaxYearsBack + " years ago." : null;
        }

        /// <summary>The day to show for a date from the address bar; today when it is missing or not allowed.</summary>
        public static DateTime DayOrToday(DateTime? date, DateTime today) => date.HasValue && DateError(date.Value, today) == null ? date.Value.Date : today;

        public static DateTime Monday(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

        public static DateTime MonthStart(DateTime date) => new DateTime(date.Year, date.Month, 1);

        /// <summary>Whole percent of a goal, 0–100 for a progress bar.</summary>
        public static int Percent(decimal value, decimal goal) => goal <= 0 ? 0 : (int)Math.Max(0, Math.Min(100, Math.Floor(value * 100 / goal)));

        /// <summary>How far the weight has moved from the start to the target, up or down.</summary>
        public static int WeightPercent(decimal start, decimal current, decimal target)
        {
            if (start == target)
            {
                return current == target ? 100 : 0;
            }

            return Percent((start - current) / (start - target), 1);
        }
    }
}
