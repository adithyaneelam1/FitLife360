using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Wellness;

namespace FitLife360.Services.Tracking
{
    /// <summary>Daily totals of a person's own records, for the dashboard and the reports.</summary>
    public class TrackingReportService : TrackingServiceBase
    {
        public TrackingReportService(FitLife360DbContext db)
            : base(db)
        {
        }

        /// <summary>Both days included; meant for a week or a month.</summary>
        public async Task<TrackingReport> GetAsync(DateTime from, DateTime to, Actor actor)
        {
            var weights = await InRange<WeightEntry>(from, to, actor).ToDictionaryAsync(e => e.LoggedOn, e => e.WeightKg);
            var foods = (await InRange<FoodLogEntry>(from, to, actor).ToListAsync()).ToLookup(e => e.LoggedOn);
            var water = (await InRange<WaterEntry>(from, to, actor).ToListAsync()).ToLookup(e => e.LoggedOn);
            var workouts = (await InRange<WorkoutLog>(from, to, actor).ToListAsync()).ToLookup(e => e.LoggedOn);
            return new TrackingReport
            {
                From = from,
                To = to,
                Profile = await MyProfileAsync(actor),
                Days = Enumerable.Range(0, (to - from).Days + 1).Select(i => from.AddDays(i)).Select(date => new TrackingDay
                {
                    Date = date,
                    WeightKg = weights.TryGetValue(date, out var weight) ? weight : (decimal?)null,
                    Nutrition = new NutritionTotals(foods[date].ToList()),
                    WaterMl = water[date].Sum(e => e.AmountMl),
                    Workouts = workouts[date].Count(),
                    WorkoutMinutes = workouts[date].Sum(e => e.DurationMinutes)
                }).ToList()
            };
        }

        /// <param name="days">Length of the charted period, ending today.</param>
        public async Task<TrackingDashboard> GetDashboardAsync(int days, Actor actor)
        {
            var today = TrackingRules.Today;
            var monday = TrackingRules.Monday(today);
            var period = await GetAsync(today.AddDays(1 - days), today, actor);
            var latest = await Mine<WeightEntry>(actor).AsNoTracking().OrderByDescending(e => e.LoggedOn).FirstOrDefaultAsync();
            var dashboard = new TrackingDashboard
            {
                Period = period,
                Week = await GetAsync(monday, monday.AddDays(6), actor),
                Today = period.Days.Last(),
                LatestWeight = latest
            };

            var profile = period.Profile;
            if (latest != null && profile.HeightCm.HasValue)
            {
                dashboard.Bmi = HealthCalculations.Bmi(latest.WeightKg, profile.HeightCm.Value);
            }

            if (latest != null && profile.TargetWeightKg.HasValue)
            {
                // Goals set before the first weight start from the first weight.
                var start = profile.StartWeightKg ?? await Mine<WeightEntry>(actor).OrderBy(e => e.LoggedOn).Select(e => e.WeightKg).FirstAsync();
                dashboard.WeightGoalPercent = TrackingRules.WeightPercent(start, latest.WeightKg, profile.TargetWeightKg.Value);
            }

            return dashboard;
        }

        private IQueryable<T> InRange<T>(DateTime from, DateTime to, Actor actor) where T : TrackingEntry
        {
            return Mine<T>(actor).AsNoTracking().Where(e => e.LoggedOn >= from && e.LoggedOn <= to);
        }
    }
}
