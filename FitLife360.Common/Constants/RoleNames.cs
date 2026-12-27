using System.Collections.Generic;

namespace FitLife360.Common.Constants
{
    /// <summary>
    /// Application security roles. Seeded into AspNetRoles by the Data layer migration.
    /// </summary>
    public static class RoleNames
    {
        public const string Admin = "Admin";
        public const string Trainer = "Trainer";
        public const string Member = "Member";

        /// <summary>Phase 2: adds and edits food information; cannot verify or publish.</summary>
        public const string FoodEditor = "FoodEditor";

        /// <summary>For [Authorize(Roles = …)]: Admin or Food Editor.</summary>
        public const string AdminOrFoodEditor = Admin + "," + FoodEditor;

        public static readonly IReadOnlyList<string> All = new[] { Admin, Trainer, Member, FoodEditor };
    }
}
