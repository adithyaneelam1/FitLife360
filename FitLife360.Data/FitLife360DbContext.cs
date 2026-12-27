using System;
using System.Data.Entity;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Entities;
using FitLife360.Core.Entities.Accounts;
using FitLife360.Core.Entities.Diet;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Data.Identity;
using Microsoft.AspNet.Identity.EntityFramework;

namespace FitLife360.Data
{
    /// <summary>
    /// Single EF6 context for Identity and all FitLife360 domain tables.
    /// Phase 1 contains only the ASP.NET Identity tables.
    /// </summary>
    public class FitLife360DbContext : IdentityDbContext<ApplicationUser>
    {
        public const string ConnectionStringName = "FitLife360Connection";

        /// <summary>Using the context never creates or changes a database; only an explicit migration does.</summary>
        static FitLife360DbContext()
        {
            Database.SetInitializer<FitLife360DbContext>(null);
        }

        public FitLife360DbContext()
            : base("name=" + ConnectionStringName, throwIfV1Schema: false)
        {
        }

        public static FitLife360DbContext Create()
        {
            return new FitLife360DbContext();
        }

        // ----- Phase 2: Food & Nutrition Encyclopedia -----
        public DbSet<Language> Languages { get; set; }

        public DbSet<Source> Sources { get; set; }

        public DbSet<Nutrient> Nutrients { get; set; }

        public DbSet<FoodCategory> FoodCategories { get; set; }

        public DbSet<FoodCategoryTranslation> FoodCategoryTranslations { get; set; }

        public DbSet<Food> Foods { get; set; }

        public DbSet<FoodName> FoodNames { get; set; }

        public DbSet<FoodVariety> FoodVarieties { get; set; }

        public DbSet<FoodImage> FoodImages { get; set; }

        public DbSet<FoodHealthNote> FoodHealthNotes { get; set; }

        public DbSet<FoodReference> FoodReferences { get; set; }

        public DbSet<NutritionProfile> NutritionProfiles { get; set; }

        public DbSet<NutrientValue> NutrientValues { get; set; }

        public DbSet<NutritionProfileHistoryEntry> NutritionProfileHistory { get; set; }

        public DbSet<FoodAuditEntry> FoodAuditLog { get; set; }

        // ----- Fitness: gyms, trainers, exercises and workout plans -----
        public DbSet<Gym> Gyms { get; set; }

        public DbSet<GymMembershipPlan> GymMembershipPlans { get; set; }

        public DbSet<GymMembership> GymMemberships { get; set; }

        public DbSet<Trainer> Trainers { get; set; }

        public DbSet<Exercise> Exercises { get; set; }

        public DbSet<WorkoutPlan> WorkoutPlans { get; set; }

        public DbSet<WorkoutPlanExercise> WorkoutPlanExercises { get; set; }

        // ----- Yoga classes, bookings and wellness content -----
        public DbSet<YogaClass> YogaClasses { get; set; }

        public DbSet<YogaBooking> YogaBookings { get; set; }

        public DbSet<WellnessContent> WellnessContents { get; set; }

        // ----- Personal tracking: private to the person in UserId -----
        public DbSet<TrackingProfile> TrackingProfiles { get; set; }

        public DbSet<WeightEntry> WeightEntries { get; set; }

        public DbSet<FoodLogEntry> FoodLogEntries { get; set; }

        public DbSet<WaterEntry> WaterEntries { get; set; }

        public DbSet<WorkoutLog> WorkoutLogs { get; set; }

        // ----- Diet Planner: everything except FoodDietInfo is private to the person in UserId -----
        public DbSet<FoodDietInfo> FoodDietInfo { get; set; }

        public DbSet<DietPreferences> DietPreferences { get; set; }

        public DbSet<MealPlan> MealPlans { get; set; }

        public DbSet<MealPlanItem> MealPlanItems { get; set; }

        // ----- Administrative changes to accounts and roles -----
        public DbSet<AccountAuditEntry> AccountAuditLog { get; set; }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Store all DateTime values as datetime2 (avoids datetime range/precision issues).
            modelBuilder.Properties<DateTime>().Configure(c => c.HasColumnType("datetime2"));

            // Fluent configurations in FitLife360.Data.Configurations.
            modelBuilder.Configurations.AddFromAssembly(typeof(FitLife360DbContext).Assembly);
        }

        public override int SaveChanges()
        {
            StampAuditFields();
            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            StampAuditFields();
            return base.SaveChangesAsync(cancellationToken);
        }

        private void StampAuditFields()
        {
            var now = DateTime.UtcNow;
            foreach (var entry in ChangeTracker.Entries<BaseEntity>()
                         .Where(e => e.State == EntityState.Added || e.State == EntityState.Modified))
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Entity.CreatedAtUtc = now;
                }
                else
                {
                    entry.Property(e => e.CreatedAtUtc).IsModified = false;
                    entry.Entity.UpdatedAtUtc = now;
                }
            }
        }
    }
}
