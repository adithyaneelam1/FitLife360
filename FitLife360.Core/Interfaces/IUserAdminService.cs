using System.Threading.Tasks;
using FitLife360.Core.Accounts;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;

namespace FitLife360.Core.Interfaces
{
    /// <summary>
    /// Accounts and roles, for Admins only. Every call checks in the database that the caller is still
    /// an active Admin, and every change is written together with its audit record.
    /// </summary>
    public interface IUserAdminService
    {
        Task<OperationResult<PagedResult<UserListItem>>> SearchAsync(UserListCriteria criteria, Actor actor);

        Task<OperationResult<UserDetails>> GetDetailsAsync(string userId, Actor actor);

        Task<OperationResult<PagedResult<AccountAuditItem>>> SearchHistoryAsync(AccountAuditCriteria criteria, Actor actor);

        /// <summary>Creates a Member without a password; they choose one through a reset link.</summary>
        Task<OperationResult<string>> CreateAsync(CreateUserInput input, Actor actor);

        Task<OperationResult> ActivateAsync(string userId, Actor actor);

        Task<OperationResult> DeactivateAsync(string userId, string reason, Actor actor);

        Task<OperationResult> LockAsync(string userId, LockDuration duration, string reason, Actor actor);

        Task<OperationResult> UnlockAsync(string userId, Actor actor);

        /// <summary>Giving Admin access also needs the acting Admin's own password.</summary>
        Task<OperationResult> AddRoleAsync(string userId, string role, string actorPassword, Actor actor);

        Task<OperationResult> RemoveRoleAsync(string userId, string role, Actor actor);

        /// <summary>Replaces earlier codes and ends open sessions. For another Admin's account it also needs the acting Admin's own password.</summary>
        Task<OperationResult<PasswordResetCode>> CreateResetCodeAsync(string userId, string actorPassword, Actor actor);

        /// <summary>Used by the person who received the link; needs no sign-in, only a valid code.</summary>
        Task<OperationResult> ResetPasswordAsync(string userId, string code, string newPassword);
    }
}
