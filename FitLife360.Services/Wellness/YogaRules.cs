using System;
using FitLife360.Core.Enums;

namespace FitLife360.Services.Wellness
{
    public static class YogaRules
    {
        private const int IndiaOffsetMinutes = 330; // UTC+5:30 all year

        public static DateTime ToUtc(DateTime india) => DateTime.SpecifyKind(india.AddMinutes(-IndiaOffsetMinutes), DateTimeKind.Utc);

        public static DateTime ToIndia(DateTime utc) => DateTime.SpecifyKind(utc.AddMinutes(IndiaOffsetMinutes), DateTimeKind.Unspecified);

        /// <summary>Null when a class may start then.</summary>
        public static string StartError(DateTime startsAtUtc, DateTime nowUtc)
        {
            if (startsAtUtc <= nowUtc)
            {
                return "The class must start in the future.";
            }

            return startsAtUtc > nowUtc.AddDays(365) ? "The class must start within one year." : null;
        }

        public static string Describe(YogaClassStatus status, DateTime startsAtUtc, int minutes, DateTime nowUtc)
        {
            if (status != YogaClassStatus.Published || startsAtUtc > nowUtc)
            {
                return status.ToString();
            }

            return startsAtUtc.AddMinutes(minutes) > nowUtc ? "In progress" : "Ended";
        }

        public static string DescribeBooking(YogaBookingStatus booking, YogaClassStatus status, DateTime startsAtUtc, int minutes, DateTime nowUtc)
        {
            if (booking == YogaBookingStatus.Cancelled)
            {
                return "You cancelled";
            }

            if (status == YogaClassStatus.Cancelled)
            {
                return "Class cancelled";
            }

            var described = Describe(status, startsAtUtc, minutes, nowUtc);
            return described == "Published" ? "Booked" : described;
        }
    }
}
