using System;
using FitLife360.Core.Enums;

namespace FitLife360.Services.Fitness
{
    public static class MembershipRules
    {
        public const int MaxDaysAhead = 365;

        /// <summary>Today in India (UTC+5:30, no daylight saving), where the gyms are.</summary>
        public static DateTime Today => DateTime.UtcNow.AddMinutes(330).Date;

        /// <summary>Last day included: a 1-month membership from 10 January ends on 9 February.</summary>
        public static DateTime EndDate(DateTime startsOn, int months) => startsOn.Date.AddMonths(months).AddDays(-1);

        /// <summary>Null when the start date is acceptable.</summary>
        public static string StartDateError(DateTime? startsOn, DateTime today)
        {
            if (!startsOn.HasValue)
            {
                return "Enter a start date.";
            }

            if (startsOn.Value.Date < today)
            {
                return "The start date cannot be in the past.";
            }

            return startsOn.Value.Date > today.AddDays(MaxDaysAhead) ? "The start date must be within one year." : null;
        }

        public static string Describe(MembershipStatus status, DateTime? startsOn, DateTime? endsOn, DateTime today)
        {
            if (status != MembershipStatus.Active)
            {
                return status == MembershipStatus.Requested ? "Waiting for the gym" : status.ToString();
            }

            if (endsOn < today)
            {
                return "Expired";
            }

            return startsOn > today ? "Starts soon" : "Active";
        }
    }
}
