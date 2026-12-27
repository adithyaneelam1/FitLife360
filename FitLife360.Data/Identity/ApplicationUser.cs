using System;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;

namespace FitLife360.Data.Identity
{
    /// <summary>
    /// ASP.NET Identity 2 user (AspNetUsers table) with FitLife360 profile basics.
    /// Detailed fitness profile data will live in a separate UserProfile table (later phase).
    /// </summary>
    public class ApplicationUser : IdentityUser
    {
        public const string FullNameClaimType = "FitLife360:FullName";

        [Required]
        [StringLength(50)]
        public string FirstName { get; set; }

        [Required]
        [StringLength(50)]
        public string LastName { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public string FullName => $"{FirstName} {LastName}".Trim();

        public async Task<ClaimsIdentity> GenerateUserIdentityAsync(UserManager<ApplicationUser> manager)
        {
            var identity = await manager.CreateIdentityAsync(this, DefaultAuthenticationTypes.ApplicationCookie);
            identity.AddClaim(new Claim(FullNameClaimType, FullName));
            return identity;
        }
    }
}
