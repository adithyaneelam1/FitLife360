using System.Linq;
using System.Security.Claims;
using System.Security.Principal;
using FitLife360.Core.Security;
using FitLife360.Data.Identity;
using Microsoft.AspNet.Identity;

namespace FitLife360.Web.Infrastructure
{
    public static class PrincipalExtensions
    {
        /// <summary>
        /// The signed-in user as a service-layer Actor (id, display name, role claims from the
        /// authentication cookie). Null for anonymous requests.
        /// </summary>
        public static Actor ToActor(this IPrincipal principal)
        {
            var identity = principal?.Identity as ClaimsIdentity;
            if (identity == null || !identity.IsAuthenticated)
            {
                return null;
            }

            var roles = identity.FindAll(identity.RoleClaimType).Select(c => c.Value);
            var displayName = identity.FindFirst(ApplicationUser.FullNameClaimType)?.Value ?? identity.Name;
            return new Actor(identity.GetUserId(), displayName, roles);
        }
    }
}
