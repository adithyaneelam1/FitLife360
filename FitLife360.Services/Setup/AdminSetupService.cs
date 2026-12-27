using System;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Common.Constants;
using FitLife360.Core.Interfaces;
using FitLife360.Data;

namespace FitLife360.Services.Setup
{
    public class AdminSetupService : IAdminSetupService
    {
        private readonly FitLife360DbContext _db;

        public AdminSetupService(FitLife360DbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public Task<bool> IsAdminConfiguredAsync()
        {
            return _db.Roles.AsNoTracking()
                .AnyAsync(r => r.Name == RoleNames.Admin && r.Users.Any());
        }

        public bool IsAdminConfigured()
        {
            return _db.Roles.AsNoTracking()
                .Any(r => r.Name == RoleNames.Admin && r.Users.Any());
        }
    }
}
