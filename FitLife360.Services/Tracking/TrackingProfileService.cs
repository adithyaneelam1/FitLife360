using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Wellness;

namespace FitLife360.Services.Tracking
{
    /// <summary>A person's height and goals.</summary>
    public class TrackingProfileService : TrackingServiceBase
    {
        public TrackingProfileService(FitLife360DbContext db)
            : base(db)
        {
        }

        public Task<TrackingProfile> GetAsync(Actor actor) => MyProfileAsync(actor);

        public Task<OperationResult> SaveHeightAsync(HeightInput input, Actor actor)
        {
            return SaveAsync(input, input?.RowVersion, actor, (profile, latest) =>
            {
                profile.HeightCm = input.HeightCm;
                return null;
            });
        }

        public Task<OperationResult> SaveGoalsAsync(GoalsInput input, Actor actor)
        {
            return SaveAsync(input, input?.RowVersion, actor, (profile, latest) =>
            {
                var target = input.TargetWeightKg;
                if (target != profile.TargetWeightKg)
                {
                    // Losing weight below the healthy range is not a goal this site supports.
                    if (target.HasValue && profile.HeightCm.HasValue && (latest == null || target < latest) &&
                        HealthCalculations.Bmi(target.Value, profile.HeightCm.Value) < HealthCalculations.HealthyBmiMin)
                    {
                        return "This target is below the healthy weight range for your height. Choose a higher one or talk to a doctor.";
                    }

                    profile.TargetWeightKg = target;
                    profile.StartWeightKg = target.HasValue ? latest : null;
                }

                profile.DailyCalories = input.DailyCalories;
                profile.DailyProteinGrams = input.DailyProteinGrams;
                profile.DailyWaterMl = input.DailyWaterMl;
                profile.WeeklyWorkoutDays = input.WeeklyWorkoutDays;
                profile.WeeklyWorkoutMinutes = input.WeeklyWorkoutMinutes;
                return null;
            });
        }

        /// <param name="apply">Gets the profile and the latest weight; returns an error or null.</param>
        private async Task<OperationResult> SaveAsync(object input, string rowVersion, Actor actor, Func<TrackingProfile, decimal?, string> apply)
        {
            var auth = RequireSignedIn(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult.Invalid(errors);
            }

            var profile = await Db.TrackingProfiles.SingleOrDefaultAsync(p => p.UserId == actor.UserId);
            var isNew = profile == null;
            if (isNew)
            {
                profile = new TrackingProfile { UserId = actor.UserId };
            }
            else
            {
                var version = CheckVersion(profile, profile.RowVersion, rowVersion);
                if (!version.Succeeded)
                {
                    return version;
                }
            }

            var latest = await Mine<WeightEntry>(actor).OrderByDescending(e => e.LoggedOn).Select(e => (decimal?)e.WeightKg).FirstOrDefaultAsync();
            var error = apply(profile, latest);
            if (error != null)
            {
                return OperationResult.Invalid(error);
            }

            if (isNew)
            {
                Db.TrackingProfiles.Add(profile);
            }

            return await SaveChangesAsync();
        }
    }
}
