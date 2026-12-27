using System;
using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Services.Tracking;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Pages with a person's private health records: login needed, never cached. The services return
    /// only the current person's records, whatever their role.
    /// </summary>
    [FitLifeAuthorize]
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public abstract class TrackingControllerBase : AppControllerBase
    {
        /// <summary>The day from the address bar, or today when it is missing or not allowed.</summary>
        protected static DateTime Day(DateTime? date) => TrackingRules.DayOrToday(date, TrackingRules.Today);

        /// <summary>A date for a link: always yyyy-MM-dd, whatever the server culture.</summary>
        protected static string Iso(DateTime? date) => date?.ToString("yyyy-MM-dd");
    }
}
