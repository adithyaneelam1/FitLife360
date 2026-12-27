using System;
using System.Collections.Generic;
using FitLife360.Common.Constants;

namespace FitLife360.Core.Security
{
    /// <summary>
    /// The signed-in user performing an operation. Services enforce role rules themselves
    /// (defence in depth), independent of controller attributes.
    /// </summary>
    public sealed class Actor
    {
        private readonly HashSet<string> _roles;

        public Actor(string userId, string displayName, IEnumerable<string> roles)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new ArgumentException("A user id is required.", nameof(userId));
            }

            UserId = userId;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? userId : displayName.Trim();
            _roles = new HashSet<string>(roles ?? new string[0], StringComparer.OrdinalIgnoreCase);
        }

        public string UserId { get; }

        public string DisplayName { get; }

        public bool IsInRole(string role) => _roles.Contains(role);

        public bool IsAdmin => IsInRole(RoleNames.Admin);

        public bool IsFoodEditor => IsInRole(RoleNames.FoodEditor);

        /// <summary>Admin or Food Editor: may add and edit food information.</summary>
        public bool CanEditFoodContent => IsAdmin || IsFoodEditor;
    }
}
