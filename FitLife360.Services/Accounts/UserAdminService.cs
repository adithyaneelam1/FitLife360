using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Common.Constants;
using FitLife360.Core.Accounts;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Accounts;
using FitLife360.Core.Enums;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Data.Identity;
using FitLife360.Services.Admin;
using FitLife360.Services.Common;
using FitLife360.Services.Fitness;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;

namespace FitLife360.Services.Accounts
{
    public class UserAdminService : FitnessServiceBase, IUserAdminService
    {
        /// <summary>All account changes wait for each other, so two Admins can't remove one another at once.</summary>
        private const string LockName = "FitLife360.Accounts";

        private const string BadLink = "This link is not valid any more. Ask an Admin for a new one.";

        private const int MaxPage = 100000;

        private readonly UserManager<ApplicationUser> _users;

        /// <param name="users">Must use the same context, so that its changes share the transaction.</param>
        public UserAdminService(FitLife360DbContext db, UserManager<ApplicationUser> users)
            : base(db)
        {
            _users = users ?? throw new ArgumentNullException(nameof(users));
        }

        // ---------- Reading ----------

        public async Task<OperationResult<PagedResult<UserListItem>>> SearchAsync(UserListCriteria criteria, Actor actor)
        {
            var allowed = await CheckActorAsync(actor);
            if (!allowed.Succeeded)
            {
                return OperationResult<PagedResult<UserListItem>>.From(allowed);
            }

            criteria = criteria ?? new UserListCriteria();
            var now = DateTime.UtcNow;
            var query = Db.Users.AsNoTracking();

            var text = (criteria.Query ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                query = query.Where(u => u.Email.Contains(text) || (u.FirstName + " " + u.LastName).Contains(text));
            }

            if (string.Equals(criteria.Role, UserListCriteria.NoRole, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => !u.Roles.Any());
            }
            else if (!string.IsNullOrWhiteSpace(criteria.Role))
            {
                var role = criteria.Role;
                query = query.Where(u => u.Roles.Any(ur => Db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
            }

            switch (criteria.Status)
            {
                case AccountStatus.Active:
                    query = query.Where(u => u.IsActive && !(u.LockoutEnabled && u.LockoutEndDateUtc != null && u.LockoutEndDateUtc > now));
                    break;
                case AccountStatus.Inactive:
                    query = query.Where(u => !u.IsActive);
                    break;
                case AccountStatus.LockedOut:
                    query = query.Where(u => u.IsActive && u.LockoutEnabled && u.LockoutEndDateUtc != null && u.LockoutEndDateUtc > now);
                    break;
            }

            var result = new PagedResult<UserListItem> { PageSize = AccountRules.PageSize, TotalCount = await query.CountAsync() };
            result.Page = ClampPage(criteria.Page, result.TotalPages);
            var users = await query.Include(u => u.Roles)
                .OrderByDescending(u => u.CreatedAtUtc).ThenBy(u => u.Id)
                .Skip((result.Page - 1) * result.PageSize).Take(result.PageSize)
                .ToListAsync();
            var roles = await RoleNamesByIdAsync();
            result.Items = users.Select(u => Fill(new UserListItem(), u, roles, now)).ToList();
            return OperationResult<PagedResult<UserListItem>>.Success(result);
        }

        public async Task<OperationResult<UserDetails>> GetDetailsAsync(string userId, Actor actor)
        {
            var allowed = await CheckActorAsync(actor);
            if (!allowed.Succeeded)
            {
                return OperationResult<UserDetails>.From(allowed);
            }

            var user = await Db.Users.AsNoTracking().Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == userId);
            if (user == null)
            {
                return OperationResult<UserDetails>.NotFound("Account not found.");
            }

            var now = DateTime.UtcNow;
            var details = Fill(new UserDetails(), user, await RoleNamesByIdAsync(), now);
            var locked = IsLocked(user, now);
            details.HasPassword = user.PasswordHash != null;
            details.FailedPasswordChecks = user.AccessFailedCount;
            details.LockedUntilUtc = locked ? user.LockoutEndDateUtc : null;
            details.IsLockedIndefinitely = locked && user.LockoutEndDateUtc >= AccountRules.IndefiniteLockEndUtc;
            details.IsSelf = user.Id == actor.UserId;
            details.IsLastActiveAdmin = details.Roles.Contains(RoleNames.Admin) && await CountOtherUsableAdminsAsync(user.Id) == 0;
            details.RecentHistory = await ToItems(Db.AccountAuditLog.AsNoTracking().Where(e => e.TargetUserId == userId)
                .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id).Take(10)).ToListAsync();
            return OperationResult<UserDetails>.Success(details);
        }

        public async Task<OperationResult<PagedResult<AccountAuditItem>>> SearchHistoryAsync(AccountAuditCriteria criteria, Actor actor)
        {
            var allowed = await CheckActorAsync(actor);
            if (!allowed.Succeeded)
            {
                return OperationResult<PagedResult<AccountAuditItem>>.From(allowed);
            }

            criteria = criteria ?? new AccountAuditCriteria();
            IQueryable<AccountAuditEntry> query = Db.AccountAuditLog.AsNoTracking();
            var text = (criteria.Query ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                query = query.Where(e => e.TargetDisplayName.Contains(text) || e.ActorDisplayName.Contains(text));
            }

            if (!string.IsNullOrWhiteSpace(criteria.UserId))
            {
                var userId = criteria.UserId;
                query = query.Where(e => e.TargetUserId == userId);
            }

            if (criteria.Action.HasValue)
            {
                var action = criteria.Action.Value;
                query = query.Where(e => e.Action == action);
            }

            var result = new PagedResult<AccountAuditItem> { PageSize = AccountRules.PageSize, TotalCount = await query.CountAsync() };
            result.Page = ClampPage(criteria.Page, result.TotalPages);
            result.Items = await ToItems(query.OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id)
                .Skip((result.Page - 1) * result.PageSize).Take(result.PageSize)).ToListAsync();
            return OperationResult<PagedResult<AccountAuditItem>>.Success(result);
        }

        // ---------- Accounts ----------

        public async Task<OperationResult<string>> CreateAsync(CreateUserInput input, Actor actor)
        {
            var errors = Check(input);
            if (errors.Count > 0)
            {
                return OperationResult<string>.Invalid(errors);
            }

            var email = input.Email.Trim();
            var user = new ApplicationUser { UserName = email, Email = email, FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), LockoutEnabled = true };
            var result = await RunLockedAsync(LockName, async () =>
            {
                var allowed = await CheckActorAsync(actor);
                if (!allowed.Succeeded)
                {
                    return allowed;
                }

                if (await Db.Users.AnyAsync(u => u.Email == email || u.UserName == email))
                {
                    return OperationResult.Invalid("There is already an account with this email address.");
                }

                user.Roles.Add(new IdentityUserRole { UserId = user.Id, RoleId = await RoleIdAsync(RoleNames.Member) });
                user.SecurityStamp = Guid.NewGuid().ToString();
                Db.Users.Add(user);
                Audit(AccountAuditAction.Created, user, actor, "Role: " + RoleNames.Member);
                return await SaveChangesAsync();
            });
            return result.Succeeded ? OperationResult<string>.Success(user.Id) : OperationResult<string>.From(result);
        }

        public Task<OperationResult> ActivateAsync(string userId, Actor actor)
        {
            return ChangeAsync(userId, actor, user =>
            {
                if (user.IsActive)
                {
                    return Done(OperationResult.Conflict("This account is already active."));
                }

                user.IsActive = true;
                Audit(AccountAuditAction.Activated, user, actor, null);
                return Done(OperationResult.Success());
            });
        }

        public Task<OperationResult> DeactivateAsync(string userId, string reason, Actor actor)
        {
            return ChangeAsync(userId, actor, async user =>
            {
                if (!user.IsActive)
                {
                    return OperationResult.Conflict("This account is already deactivated.");
                }

                var allowed = await CheckAccessLossAsync(user, actor, "deactivate");
                if (allowed.Succeeded)
                {
                    user.IsActive = false;
                    EndSessions(user);
                    Audit(AccountAuditAction.Deactivated, user, actor, Reason(reason));
                }

                return allowed;
            });
        }

        public Task<OperationResult> LockAsync(string userId, LockDuration duration, string reason, Actor actor)
        {
            return ChangeAsync(userId, actor, async user =>
            {
                var now = DateTime.UtcNow;
                var end = AccountRules.LockEndUtc(duration, now);
                if (end == null)
                {
                    return OperationResult.Invalid("Choose how long the account stays locked.");
                }

                if (!user.IsActive)
                {
                    return OperationResult.Conflict("This account is deactivated, so nobody can sign in with it.");
                }

                var allowed = await CheckAccessLossAsync(user, actor, "lock");
                if (allowed.Succeeded)
                {
                    user.LockoutEnabled = true;
                    user.LockoutEndDateUtc = end;
                    EndSessions(user);
                    var until = duration == LockDuration.UntilUnlocked ? "Until unlocked" : "Until " + end.Value.ToString("yyyy-MM-dd HH:mm") + " UTC";
                    var why = Reason(reason);
                    Audit(AccountAuditAction.Locked, user, actor, why == null ? until : until + ". " + why);
                }

                return allowed;
            });
        }

        public Task<OperationResult> UnlockAsync(string userId, Actor actor)
        {
            return ChangeAsync(userId, actor, user =>
            {
                if (!IsLocked(user, DateTime.UtcNow))
                {
                    return Done(OperationResult.Conflict("This account is not locked."));
                }

                user.LockoutEndDateUtc = null;
                user.AccessFailedCount = 0;
                Audit(AccountAuditAction.Unlocked, user, actor, null);
                return Done(OperationResult.Success());
            });
        }

        // ---------- Roles ----------

        public async Task<OperationResult> AddRoleAsync(string userId, string role, string actorPassword, Actor actor)
        {
            var name = AccountRules.KnownRole(role);
            if (name == null)
            {
                return OperationResult.Invalid("Choose a role.");
            }

            if (name == RoleNames.Admin)
            {
                var confirmed = await ConfirmPasswordAsync(actor, actorPassword);
                if (!confirmed.Succeeded)
                {
                    return confirmed;
                }
            }

            return await ChangeAsync(userId, actor, async user =>
            {
                var roleId = await RoleIdAsync(name);
                if (user.Roles.Any(r => r.RoleId == roleId))
                {
                    return OperationResult.Conflict("This account already has the role " + name + ".");
                }

                if (name == RoleNames.Admin && (!user.IsActive || IsLocked(user, DateTime.UtcNow) || user.PasswordHash == null))
                {
                    return OperationResult.Conflict("Only an active, unlocked account whose owner has chosen a password can become an Admin.");
                }

                user.Roles.Add(new IdentityUserRole { UserId = user.Id, RoleId = roleId });
                if (name == RoleNames.Admin)
                {
                    EndSessions(user); // also cancels password links made while no confirmation was needed
                }

                Audit(AccountAuditAction.RoleAdded, user, actor, name);
                return OperationResult.Success();
            });
        }

        public async Task<OperationResult> RemoveRoleAsync(string userId, string role, Actor actor)
        {
            var name = AccountRules.KnownRole(role);
            if (name == null)
            {
                return OperationResult.Invalid("Choose a role.");
            }

            return await ChangeAsync(userId, actor, async user =>
            {
                var roleId = await RoleIdAsync(name);
                var held = user.Roles.SingleOrDefault(r => r.RoleId == roleId);
                if (held == null)
                {
                    return OperationResult.Conflict("This account does not have the role " + name + ".");
                }

                if (name == RoleNames.Admin)
                {
                    var allowed = await CheckAccessLossAsync(user, actor, "remove Admin access from");
                    if (!allowed.Succeeded)
                    {
                        return allowed;
                    }
                }

                Db.Set<IdentityUserRole>().Remove(held);
                EndSessions(user);
                Audit(AccountAuditAction.RoleRemoved, user, actor, name);
                return OperationResult.Success();
            });
        }

        // ---------- Passwords ----------

        public async Task<OperationResult<PasswordResetCode>> CreateResetCodeAsync(string userId, string actorPassword, Actor actor)
        {
            var allowed = await CheckActorAsync(actor);
            if (!allowed.Succeeded)
            {
                return OperationResult<PasswordResetCode>.From(allowed);
            }

            // Always for an Admin's account: the link would otherwise be a way around the check for giving Admin access.
            var confirmed = false;
            if (await IsAdminAsync(userId))
            {
                var check = await ConfirmPasswordAsync(actor, actorPassword);
                if (!check.Succeeded)
                {
                    return OperationResult<PasswordResetCode>.From(check);
                }

                confirmed = true;
            }

            PasswordResetCode code = null;
            var result = await ChangeAsync(userId, actor, async user =>
            {
                if (user.Id == actor.UserId)
                {
                    return OperationResult.Conflict("You can't create a reset link for your own account. Ask another Admin to do it.");
                }

                if (!user.IsActive)
                {
                    return OperationResult.Conflict("Activate this account first.");
                }

                if (!confirmed && await IsAdminAsync(user.Id))
                {
                    return OperationResult.Conflict("This account just became an Admin. Reload the page and try again.");
                }

                EndSessions(user); // earlier links stop working, so a lost one can't be used
                code = new PasswordResetCode
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email,
                    Code = await _users.GeneratePasswordResetTokenAsync(user.Id),
                    IsLocked = IsLocked(user, DateTime.UtcNow)
                };
                Audit(AccountAuditAction.ResetLinkCreated, user, actor, null);
                return OperationResult.Success();
            });
            return result.Succeeded ? OperationResult<PasswordResetCode>.Success(code) : OperationResult<PasswordResetCode>.From(result);
        }

        public Task<OperationResult> ResetPasswordAsync(string userId, string code, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                return Done(OperationResult.Conflict(BadLink));
            }

            return RunLockedAsync(LockName, async () =>
            {
                var user = await LoadAsync(userId);
                if (user == null || !user.IsActive || !await _users.VerifyUserTokenAsync(userId, "ResetPassword", code))
                {
                    return OperationResult.Conflict(BadLink);
                }

                var valid = await _users.PasswordValidator.ValidateAsync(newPassword ?? string.Empty);
                if (!valid.Succeeded)
                {
                    return OperationResult.Invalid(valid.Errors);
                }

                // Also renews the security stamp: the link stops working and every session ends.
                var reset = await _users.ResetPasswordAsync(userId, code, newPassword);
                if (!reset.Succeeded)
                {
                    throw new InvalidOperationException("The password could not be reset.");
                }

                Audit(AccountAuditAction.PasswordReset, user, new Actor(user.Id, user.FullName, null), null);
                return await SaveAsync();
            });
        }

        // ---------- Helpers ----------

        private static Task<OperationResult> Done(OperationResult result) => Task.FromResult(result);

        private static int ClampPage(int page, int totalPages) => Math.Max(1, Math.Min(Math.Min(page, MaxPage), Math.Max(1, totalPages)));

        private static bool IsLocked(ApplicationUser user, DateTime now)
        {
            return user.LockoutEnabled && user.LockoutEndDateUtc.HasValue && user.LockoutEndDateUtc.Value > now;
        }

        /// <summary>Sign-in cookies and password links carry the stamp: links stop working at once, sessions soon after.</summary>
        private static void EndSessions(ApplicationUser user) => user.SecurityStamp = Guid.NewGuid().ToString();

        private static string Reason(string reason)
        {
            return string.IsNullOrWhiteSpace(reason) ? null : "Reason: " + TextNormalizer.Truncate(reason.Trim(), AccountRules.ReasonMaxLength);
        }

        private static T Fill<T>(T item, ApplicationUser user, IDictionary<string, string> roleNames, DateTime now)
            where T : UserListItem
        {
            item.Id = user.Id;
            item.FullName = user.FullName;
            item.Email = user.Email;
            item.RegisteredAtUtc = user.CreatedAtUtc;
            item.Status = DashboardCalculations.DetermineStatus(user.IsActive, user.LockoutEnabled, user.LockoutEndDateUtc, now);
            item.Roles = user.Roles.Where(r => roleNames.ContainsKey(r.RoleId)).Select(r => roleNames[r.RoleId]).OrderBy(n => n).ToList();
            return item;
        }

        private static IQueryable<AccountAuditItem> ToItems(IQueryable<AccountAuditEntry> entries)
        {
            return entries.Select(e => new AccountAuditItem
            {
                Action = e.Action,
                TargetUserId = e.TargetUserId,
                TargetDisplayName = e.TargetDisplayName,
                ActorDisplayName = e.ActorDisplayName,
                OccurredAtUtc = e.OccurredAtUtc,
                Details = e.Details
            });
        }

        /// <summary>Checks the caller, loads the account as it is now, changes it and saves, one change at a time.</summary>
        private Task<OperationResult> ChangeAsync(string userId, Actor actor, Func<ApplicationUser, Task<OperationResult>> change)
        {
            return RunLockedAsync(LockName, async () =>
            {
                var allowed = await CheckActorAsync(actor);
                if (!allowed.Succeeded)
                {
                    return allowed;
                }

                var user = await LoadAsync(userId);
                if (user == null)
                {
                    return OperationResult.NotFound("Account not found.");
                }

                var result = await change(user);
                return result.Succeeded ? await SaveAsync() : result;
            });
        }

        /// <summary>The tracked account with fresh values: this request may have read it before the lock was taken.</summary>
        private async Task<ApplicationUser> LoadAsync(string userId)
        {
            var user = string.IsNullOrWhiteSpace(userId) ? null : await Db.Users.SingleOrDefaultAsync(u => u.Id == userId);
            if (user == null)
            {
                return null;
            }

            await Db.Entry(user).ReloadAsync();
            await Db.Entry(user).Collection(u => u.Roles).Query().LoadAsync();
            return user;
        }

        /// <summary>Role claims in the cookie can be out of date, so the database decides.</summary>
        private async Task<OperationResult> CheckActorAsync(Actor actor)
        {
            var allowed = RequireAdmin(actor, "manage accounts");
            if (!allowed.Succeeded)
            {
                return allowed;
            }

            return await UsableAdmins().AnyAsync(u => u.Id == actor.UserId)
                ? OperationResult.Success()
                : OperationResult.Forbidden("Your Admin access has ended.");
        }

        private IQueryable<ApplicationUser> UsableAdmins()
        {
            var now = DateTime.UtcNow;
            return Db.Users.AsNoTracking().Where(u => u.IsActive
                && !(u.LockoutEnabled && u.LockoutEndDateUtc != null && u.LockoutEndDateUtc > now)
                && u.Roles.Any(ur => Db.Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleNames.Admin)));
        }

        private Task<int> CountOtherUsableAdminsAsync(string userId) => UsableAdmins().CountAsync(u => u.Id != userId);

        private Task<bool> IsAdminAsync(string userId)
        {
            return Db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.Roles.Any(ur => Db.Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleNames.Admin)));
        }

        private async Task<OperationResult> CheckAccessLossAsync(ApplicationUser user, Actor actor, string action)
        {
            return AccountRules.CheckAccessLoss(await IsAdminAsync(user.Id), user.Id == actor.UserId, await CountOtherUsableAdminsAsync(user.Id), action);
        }

        /// <summary>
        /// The Admin types their own password again. Wrong attempts count like failed sign-ins, so a
        /// session left open can't be used to guess it.
        /// </summary>
        private async Task<OperationResult> ConfirmPasswordAsync(Actor actor, string password)
        {
            var allowed = await CheckActorAsync(actor);
            if (!allowed.Succeeded)
            {
                return allowed;
            }

            var me = await _users.FindByIdAsync(actor.UserId);
            if (!string.IsNullOrEmpty(password) && await _users.CheckPasswordAsync(me, password))
            {
                return OperationResult.Success();
            }

            if (string.IsNullOrEmpty(password))
            {
                return OperationResult.Invalid("Enter your own password to confirm.");
            }

            await _users.AccessFailedAsync(actor.UserId);
            return OperationResult.Invalid("That is not your password. Nothing was changed.");
        }

        private Task<string> RoleIdAsync(string name) => Db.Roles.Where(r => r.Name == name).Select(r => r.Id).SingleAsync();

        private Task<Dictionary<string, string>> RoleNamesByIdAsync() => Db.Roles.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name);

        private void Audit(AccountAuditAction action, ApplicationUser target, Actor actor, string details)
        {
            Db.AccountAuditLog.Add(new AccountAuditEntry
            {
                Action = action,
                TargetUserId = target.Id,
                TargetDisplayName = TextNormalizer.Truncate(target.FullName, 150),
                ActorUserId = actor.UserId,
                ActorDisplayName = TextNormalizer.Truncate(actor.DisplayName, 150),
                OccurredAtUtc = DateTime.UtcNow,
                Details = TextNormalizer.Truncate(details, 1000)
            });
        }
    }
}
