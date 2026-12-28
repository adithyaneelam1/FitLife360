using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Accounts;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Data.Identity;
using FitLife360.Services.Accounts;
using Microsoft.AspNet.Identity;
using Microsoft.AspNet.Identity.EntityFramework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// Accounts and roles against SQL Server; needs the migration AddAccountAuditLog. Every test runs in
    /// a transaction that is rolled back, so no account stays and existing accounts keep their values.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    [TestCategory("AccountsDatabase")]
    public class UserAdminIntegrationTests
    {
        private const string Password = "Test-Only-1!";

        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private UserManager<ApplicationUser> _users;
        private string _key;
        private Actor _admin;

        private UserAdminService Service => new UserAdminService(_db, _users);

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _users = new UserManager<ApplicationUser>(new UserStore<ApplicationUser>(_db))
            {
                PasswordValidator = new PasswordValidator { RequiredLength = 8, RequireDigit = true, RequireLowercase = true, RequireUppercase = true, RequireNonLetterOrDigit = true },
                MaxFailedAccessAttemptsBeforeLockout = 5,
                DefaultAccountLockoutTimeSpan = TimeSpan.FromMinutes(15),
                UserTokenProvider = new TotpSecurityStampBasedTokenProvider<ApplicationUser, string>()
            };
            _users.UserValidator = new UserValidator<ApplicationUser>(_users) { AllowOnlyAlphanumericUserNames = false, RequireUniqueEmail = true };
            _key = "zq" + Guid.NewGuid().ToString("N").Substring(0, 8);
            _admin = ActorFor(Add("admin", RoleNames.Admin), RoleNames.Admin);
        }

        [TestCleanup]
        public void Rollback()
        {
            _users.Dispose();
            _db.Dispose();
            _scope.Dispose();
        }

        private ApplicationUser Add(string name, params string[] roles)
        {
            var email = _key + "-" + name + "@example.test";
            var user = new ApplicationUser { UserName = email, Email = email, FirstName = _key, LastName = name, LockoutEnabled = true };
            var created = _users.Create(user, Password);
            Assert.IsTrue(created.Succeeded, string.Join(" ", created.Errors));
            foreach (var role in roles)
            {
                Assert.IsTrue(_users.AddToRole(user.Id, role).Succeeded);
            }

            return user;
        }

        private static Actor ActorFor(ApplicationUser user, params string[] roles) => new Actor(user.Id, user.FullName, roles);

        private static void Ok(OperationResult result) => Assert.IsTrue(result.Succeeded, string.Join(" ", result.Errors));

        private static void Fails(OperationErrorKind kind, OperationResult result)
        {
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(kind, result.ErrorKind, string.Join(" ", result.Errors));
        }

        /// <summary>What is really stored, not what this context remembers.</summary>
        private ApplicationUser Stored(string id) => _db.Users.AsNoTracking().Include(u => u.Roles).Single(u => u.Id == id);

        private bool HasRole(string id, string role) => _db.Users.AsNoTracking().Any(u => u.Id == id && u.Roles.Any(ur => _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));

        private List<AccountAuditAction> History(string id) => _db.AccountAuditLog.AsNoTracking().Where(e => e.TargetUserId == id).OrderBy(e => e.Id).Select(e => e.Action).ToList();

        [TestMethod]
        public async Task Search_FiltersByTextRoleAndStatus()
        {
            var member = Add("member", RoleNames.Member);
            var off = Add("off", RoleNames.Member);
            var nobody = Add("nobody");
            Ok(await Service.DeactivateAsync(off.Id, null, _admin));
            Ok(await Service.LockAsync(member.Id, LockDuration.OneHour, null, _admin));

            Func<UserListCriteria, Task<string[]>> ids = async c =>
            {
                c.Query = c.Query ?? _key;
                var found = await Service.SearchAsync(c, _admin);
                Ok(found);
                return found.Value.Items.Select(i => i.Id).ToArray();
            };
            Assert.AreEqual(4, (await ids(new UserListCriteria())).Length);
            CollectionAssert.AreEqual(new[] { member.Id }, await ids(new UserListCriteria { Query = _key + " member" }));
            CollectionAssert.AreEqual(new[] { member.Id }, await ids(new UserListCriteria { Query = member.Email }));
            CollectionAssert.AreEquivalent(new[] { member.Id, off.Id }, await ids(new UserListCriteria { Role = RoleNames.Member }));
            CollectionAssert.AreEqual(new[] { nobody.Id }, await ids(new UserListCriteria { Role = UserListCriteria.NoRole }));
            CollectionAssert.AreEqual(new[] { off.Id }, await ids(new UserListCriteria { Status = AccountStatus.Inactive }));
            CollectionAssert.AreEqual(new[] { member.Id }, await ids(new UserListCriteria { Status = AccountStatus.LockedOut }));
            CollectionAssert.AreEquivalent(new[] { nobody.Id, _admin.UserId }, await ids(new UserListCriteria { Status = AccountStatus.Active }));
        }

        [TestMethod]
        public async Task Search_ShowsTwentyPerPage_AndLimitsThePageNumber()
        {
            for (var i = 0; i < 20; i++)
            {
                _db.Users.Add(new ApplicationUser { UserName = _key + i + "@example.test", Email = _key + i + "@example.test", FirstName = _key, LastName = "page" });
            }

            await _db.SaveChangesAsync();
            var last = (await Service.SearchAsync(new UserListCriteria { Query = _key, Page = 999 }, _admin)).Value;
            Assert.AreEqual(21, last.TotalCount);
            Assert.AreEqual(2, last.Page);
            Assert.AreEqual(1, last.Items.Count);
            Assert.AreEqual(20, (await Service.SearchAsync(new UserListCriteria { Query = _key, Page = -1 }, _admin)).Value.Items.Count);
        }

        [TestMethod]
        public async Task EveryCall_IsRefused_ForNonAdmins_AndForAdminsWhoLostTheirAccess()
        {
            var target = Add("target", RoleNames.Member);
            var member = Add("member", RoleNames.Member);
            var editor = Add("editor", RoleNames.FoodEditor);
            var off = Add("off", RoleNames.Admin);
            Ok(await Service.DeactivateAsync(off.Id, null, _admin));
            var locked = Add("locked", RoleNames.Admin);
            Ok(await Service.LockAsync(locked.Id, LockDuration.OneDay, null, _admin));

            var actors = new[]
            {
                null,
                ActorFor(member, RoleNames.Member),
                ActorFor(editor, RoleNames.FoodEditor),
                ActorFor(member, RoleNames.Admin), // an old or forged Admin claim
                ActorFor(off, RoleNames.Admin),
                ActorFor(locked, RoleNames.Admin)
            };
            foreach (var actor in actors)
            {
                Fails(OperationErrorKind.Forbidden, await Service.SearchAsync(null, actor));
                Fails(OperationErrorKind.Forbidden, await Service.GetDetailsAsync(target.Id, actor));
                Fails(OperationErrorKind.Forbidden, await Service.SearchHistoryAsync(null, actor));
                Fails(OperationErrorKind.Forbidden, await Service.CreateAsync(new CreateUserInput { FirstName = "a", LastName = "b", Email = _key + "-new@example.test" }, actor));
                Fails(OperationErrorKind.Forbidden, await Service.ActivateAsync(target.Id, actor));
                Fails(OperationErrorKind.Forbidden, await Service.DeactivateAsync(target.Id, null, actor));
                Fails(OperationErrorKind.Forbidden, await Service.LockAsync(target.Id, LockDuration.OneDay, null, actor));
                Fails(OperationErrorKind.Forbidden, await Service.UnlockAsync(target.Id, actor));
                Fails(OperationErrorKind.Forbidden, await Service.AddRoleAsync(target.Id, RoleNames.Trainer, null, actor));
                Fails(OperationErrorKind.Forbidden, await Service.AddRoleAsync(target.Id, RoleNames.Admin, Password, actor));
                Fails(OperationErrorKind.Forbidden, await Service.RemoveRoleAsync(target.Id, RoleNames.Member, actor));
                Fails(OperationErrorKind.Forbidden, await Service.CreateResetCodeAsync(target.Id, Password, actor));
            }

            Assert.AreEqual(0, History(target.Id).Count);
            Assert.IsTrue(HasRole(target.Id, RoleNames.Member));
        }

        [TestMethod]
        public async Task DeactivateAndActivate_EndSessions_AndAreRecordedOnce()
        {
            var user = Add("user", RoleNames.Member);
            var stamp = Stored(user.Id).SecurityStamp;
            Ok(await Service.DeactivateAsync(user.Id, "  asked for it  ", _admin));
            Assert.IsFalse(Stored(user.Id).IsActive);
            Assert.AreNotEqual(stamp, Stored(user.Id).SecurityStamp);
            Fails(OperationErrorKind.Conflict, await Service.DeactivateAsync(user.Id, null, _admin));
            Ok(await Service.ActivateAsync(user.Id, _admin));
            Assert.IsTrue(Stored(user.Id).IsActive);
            Fails(OperationErrorKind.Conflict, await Service.ActivateAsync(user.Id, _admin));
            CollectionAssert.AreEqual(new[] { AccountAuditAction.Deactivated, AccountAuditAction.Activated }, History(user.Id));

            var entry = _db.AccountAuditLog.AsNoTracking().First(e => e.TargetUserId == user.Id);
            Assert.AreEqual("Reason: asked for it", entry.Details);
            Assert.AreEqual(_admin.UserId, entry.ActorUserId);
            Assert.AreEqual(user.FullName, entry.TargetDisplayName);
            Fails(OperationErrorKind.NotFound, await Service.DeactivateAsync("missing", null, _admin));
        }

        [TestMethod]
        public async Task LockAndUnlock_DecideWhetherThePersonCanSignIn()
        {
            var user = Add("user", RoleNames.Member);
            Fails(OperationErrorKind.Validation, await Service.LockAsync(user.Id, default(LockDuration), null, _admin));
            Fails(OperationErrorKind.Conflict, await Service.UnlockAsync(user.Id, _admin));
            Ok(await Service.LockAsync(user.Id, LockDuration.UntilUnlocked, "test", _admin));
            Assert.IsTrue(await _users.IsLockedOutAsync(user.Id));
            var details = (await Service.GetDetailsAsync(user.Id, _admin)).Value;
            Assert.AreEqual(AccountStatus.LockedOut, details.Status);
            Assert.IsTrue(details.IsLockedIndefinitely);
            Ok(await Service.UnlockAsync(user.Id, _admin));
            Assert.IsFalse(await _users.IsLockedOutAsync(user.Id));
            Assert.AreEqual(0, Stored(user.Id).AccessFailedCount);
            CollectionAssert.AreEqual(new[] { AccountAuditAction.Locked, AccountAuditAction.Unlocked }, History(user.Id));
        }

        [TestMethod]
        public async Task Roles_AreAddedAndRemovedOnce_AndUnknownRolesAreRefused()
        {
            var user = Add("user", RoleNames.Member);
            Ok(await Service.AddRoleAsync(user.Id, RoleNames.Trainer, null, _admin));
            Ok(await Service.AddRoleAsync(user.Id, RoleNames.FoodEditor, null, _admin));
            Assert.IsTrue(HasRole(user.Id, RoleNames.Trainer) && HasRole(user.Id, RoleNames.FoodEditor) && HasRole(user.Id, RoleNames.Member));
            Fails(OperationErrorKind.Conflict, await Service.AddRoleAsync(user.Id, RoleNames.Trainer, null, _admin));
            Fails(OperationErrorKind.Validation, await Service.AddRoleAsync(user.Id, "Owner", null, _admin));

            var stamp = Stored(user.Id).SecurityStamp;
            Ok(await Service.RemoveRoleAsync(user.Id, RoleNames.Trainer, _admin));
            Assert.IsFalse(HasRole(user.Id, RoleNames.Trainer));
            Assert.AreNotEqual(stamp, Stored(user.Id).SecurityStamp);
            Fails(OperationErrorKind.Conflict, await Service.RemoveRoleAsync(user.Id, RoleNames.Trainer, _admin));
            Assert.AreEqual(4, _db.Roles.Count(), "no role is ever created");
        }

        [TestMethod]
        public async Task SecondAdmin_NeedsTheActingAdminsPassword_AndAReadyAccount()
        {
            var user = Add("user", RoleNames.Member);
            Fails(OperationErrorKind.Validation, await Service.AddRoleAsync(user.Id, RoleNames.Admin, null, _admin));
            Fails(OperationErrorKind.Validation, await Service.AddRoleAsync(user.Id, RoleNames.Admin, "Wrong-1!", _admin));
            Assert.AreEqual(1, Stored(_admin.UserId).AccessFailedCount);
            Assert.IsFalse(HasRole(user.Id, RoleNames.Admin));
            Ok(await Service.AddRoleAsync(user.Id, RoleNames.Admin, Password, _admin));
            Assert.IsTrue(HasRole(user.Id, RoleNames.Admin));

            var off = Add("off", RoleNames.Member);
            Ok(await Service.DeactivateAsync(off.Id, null, _admin));
            Fails(OperationErrorKind.Conflict, await Service.AddRoleAsync(off.Id, RoleNames.Admin, Password, _admin));
            var fresh = await Service.CreateAsync(new CreateUserInput { FirstName = _key, LastName = "fresh", Email = _key + "-fresh@example.test" }, _admin);
            Ok(fresh);
            Fails(OperationErrorKind.Conflict, await Service.AddRoleAsync(fresh.Value, RoleNames.Admin, Password, _admin));
        }

        [TestMethod]
        public async Task WrongPasswords_LockTheActingAdmin_LikeFailedSignIns()
        {
            var user = Add("user", RoleNames.Member);
            for (var i = 0; i < 5; i++)
            {
                Fails(OperationErrorKind.Validation, await Service.AddRoleAsync(user.Id, RoleNames.Admin, "Wrong-1!", _admin));
            }

            Fails(OperationErrorKind.Forbidden, await Service.AddRoleAsync(user.Id, RoleNames.Admin, Password, _admin));
        }

        [TestMethod]
        public async Task LastActiveAdmin_KeepsAccess()
        {
            // Inside the transaction only: the test needs an Admin who is the only usable one.
            var adminRole = _db.Roles.Single(r => r.Name == RoleNames.Admin).Id;
            await _db.Database.ExecuteSqlCommandAsync(
                "UPDATE u SET IsActive = 0 FROM dbo.AspNetUsers u JOIN dbo.AspNetUserRoles r ON r.UserId = u.Id WHERE r.RoleId = @p0 AND u.Id <> @p1", adminRole, _admin.UserId);

            Assert.IsTrue((await Service.GetDetailsAsync(_admin.UserId, _admin)).Value.IsLastActiveAdmin);
            foreach (var result in new[]
            {
                await Service.DeactivateAsync(_admin.UserId, null, _admin),
                await Service.LockAsync(_admin.UserId, LockDuration.OneHour, null, _admin),
                await Service.RemoveRoleAsync(_admin.UserId, RoleNames.Admin, _admin)
            })
            {
                Fails(OperationErrorKind.Conflict, result);
                StringAssert.Contains(result.Errors[0], "last active Admin");
            }

            Assert.IsTrue(Stored(_admin.UserId).IsActive && HasRole(_admin.UserId, RoleNames.Admin));
            Assert.AreEqual(0, History(_admin.UserId).Count);
        }

        [TestMethod]
        public async Task TwoAdmins_CantRemoveEachOther()
        {
            var second = Add("second", RoleNames.Admin);
            var secondActor = ActorFor(second, RoleNames.Admin);
            Fails(OperationErrorKind.Conflict, await Service.RemoveRoleAsync(_admin.UserId, RoleNames.Admin, _admin)); // never your own
            Ok(await Service.RemoveRoleAsync(second.Id, RoleNames.Admin, _admin));
            Fails(OperationErrorKind.Forbidden, await Service.RemoveRoleAsync(_admin.UserId, RoleNames.Admin, secondActor)); // still has the claim
            Assert.IsTrue(HasRole(_admin.UserId, RoleNames.Admin));
        }

        [TestMethod]
        public async Task PasswordLink_WorksOnce_AndNothingSecretIsRecorded()
        {
            var user = Add("user", RoleNames.Member);
            var hash = Stored(user.Id).PasswordHash;
            var made = await Service.CreateResetCodeAsync(user.Id, null, _admin);
            Ok(made);
            var code = made.Value.Code;
            Assert.AreEqual(hash, Stored(user.Id).PasswordHash, "creating a link must not change the password");

            Fails(OperationErrorKind.Validation, await Service.ResetPasswordAsync(user.Id, code, "weak"));
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(user.Id, "wrong", "Brand-New-2!"));
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(_admin.UserId, code, "Brand-New-2!"));
            Assert.AreEqual(hash, Stored(user.Id).PasswordHash);

            Ok(await Service.ResetPasswordAsync(user.Id, code, "Brand-New-2!"));
            var changed = Stored(user.Id);
            Assert.IsTrue(await _users.CheckPasswordAsync(changed, "Brand-New-2!"));
            Assert.IsFalse(await _users.CheckPasswordAsync(changed, Password));
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(user.Id, code, "Another-One-3!"));

            CollectionAssert.AreEqual(new[] { AccountAuditAction.ResetLinkCreated, AccountAuditAction.PasswordReset }, History(user.Id));
            Assert.IsTrue(_db.AccountAuditLog.AsNoTracking().Where(e => e.TargetUserId == user.Id).ToList().All(e => e.Details == null));
        }

        [TestMethod]
        public async Task NewPasswordLink_ReplacesTheEarlierOne()
        {
            var user = Add("user", RoleNames.Member);
            var lost = (await Service.CreateResetCodeAsync(user.Id, null, _admin)).Value.Code;
            var newest = (await Service.CreateResetCodeAsync(user.Id, null, _admin)).Value.Code;
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(user.Id, lost, "Brand-New-2!"));
            Ok(await Service.ResetPasswordAsync(user.Id, newest, "Brand-New-2!"));
        }

        [TestMethod]
        public async Task GivingAdminAccess_CancelsPasswordLinksMadeBefore()
        {
            // A Member's link needs no password confirmation, so it must not open an Admin's account later.
            var user = Add("user", RoleNames.Member);
            var code = (await Service.CreateResetCodeAsync(user.Id, null, _admin)).Value.Code;
            Ok(await Service.AddRoleAsync(user.Id, RoleNames.Admin, Password, _admin));
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(user.Id, code, "Brand-New-2!"));
            Assert.IsTrue(await _users.CheckPasswordAsync(Stored(user.Id), Password));
        }

        [TestMethod]
        public async Task PasswordLink_IsRefused_ForOwnDeactivatedAndUnconfirmedAdminAccounts()
        {
            Fails(OperationErrorKind.Conflict, await Service.CreateResetCodeAsync(_admin.UserId, Password, _admin));
            var other = Add("other", RoleNames.Admin);
            Fails(OperationErrorKind.Validation, await Service.CreateResetCodeAsync(other.Id, null, _admin));
            Ok(await Service.CreateResetCodeAsync(other.Id, Password, _admin));

            var user = Add("user", RoleNames.Member);
            var code = (await Service.CreateResetCodeAsync(user.Id, null, _admin)).Value.Code;
            Ok(await Service.DeactivateAsync(user.Id, null, _admin));
            Fails(OperationErrorKind.Conflict, await Service.CreateResetCodeAsync(user.Id, null, _admin));
            Fails(OperationErrorKind.Conflict, await Service.ResetPasswordAsync(user.Id, code, "Brand-New-2!"));
        }

        [TestMethod]
        public async Task Create_MakesAMemberWithoutPassword_AndRefusesDuplicates()
        {
            var input = new CreateUserInput { FirstName = " " + _key, LastName = "new ", Email = _key + "-new@example.test" };
            var id = await Service.CreateAsync(input, _admin);
            Ok(id);
            var user = Stored(id.Value);
            Assert.IsNull(user.PasswordHash);
            Assert.AreEqual(_key + " new", user.FullName);
            Assert.IsTrue(user.IsActive && user.LockoutEnabled && HasRole(user.Id, RoleNames.Member));
            Assert.AreEqual(1, user.Roles.Count);
            Fails(OperationErrorKind.Validation, await Service.CreateAsync(input, _admin));
            Fails(OperationErrorKind.Validation, await Service.CreateAsync(new CreateUserInput { FirstName = "a", LastName = "b", Email = "no email" }, _admin));

            var code = (await Service.CreateResetCodeAsync(user.Id, null, _admin)).Value.Code;
            Ok(await Service.ResetPasswordAsync(user.Id, code, "First-One-1!"));
            Assert.IsTrue(await _users.CheckPasswordAsync(Stored(user.Id), "First-One-1!"));
        }

        [TestMethod]
        public async Task History_CanBeSearched()
        {
            var user = Add("user", RoleNames.Member);
            Ok(await Service.AddRoleAsync(user.Id, RoleNames.Trainer, null, _admin));
            Ok(await Service.LockAsync(user.Id, LockDuration.OneDay, null, _admin));
            var all = (await Service.SearchHistoryAsync(new AccountAuditCriteria { Query = _key }, _admin)).Value;
            Assert.AreEqual(2, all.TotalCount);
            Assert.AreEqual(AccountAuditAction.Locked, all.Items[0].Action);
            var roles = (await Service.SearchHistoryAsync(new AccountAuditCriteria { UserId = user.Id, Action = AccountAuditAction.RoleAdded }, _admin)).Value;
            Assert.AreEqual(RoleNames.Trainer, roles.Items.Single().Details);
        }
    }
}
