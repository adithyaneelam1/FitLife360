using System.Threading.Tasks;

namespace FitLife360.Core.Interfaces
{
    public interface IAdminSetupService
    {
        /// <summary>True when at least one user holds the Admin role.</summary>
        Task<bool> IsAdminConfiguredAsync();

        /// <summary>Synchronous variant for use in synchronous MVC filter hooks.</summary>
        bool IsAdminConfigured();
    }
}
