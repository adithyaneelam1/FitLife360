using System.Data.Entity.Migrations;
using FitLife360.Common.Constants;
using FitLife360.Data.Seed;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;

namespace FitLife360.Data.Migrations
{
    internal sealed class Configuration : DbMigrationsConfiguration<FitLife360DbContext>
    {
        public Configuration()
        {
            AutomaticMigrationsEnabled = false;
            ContextKey = "FitLife360.Data.FitLife360DbContext";
            MigrationsDirectory = @"Migrations";
        }

        protected override void Seed(FitLife360DbContext context)
        {
            // Idempotent: runs after every Update-Database.
            var roleManager = new RoleManager<IdentityRole>(new RoleStore<IdentityRole>(context));

            foreach (var roleName in RoleNames.All)
            {
                if (!roleManager.RoleExists(roleName))
                {
                    roleManager.Create(new IdentityRole(roleName));
                }
            }

            // Phase 2 lookup data (insert-if-missing; never overwrites; contains no nutrient values).
            LookupDataSeeder.Seed(context);
        }
    }
}
