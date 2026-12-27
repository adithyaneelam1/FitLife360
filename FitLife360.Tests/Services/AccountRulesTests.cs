using System;
using System.Linq;
using System.Reflection;
using System.Web.Mvc;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Services.Accounts;
using FitLife360.Web.Areas.Admin.Controllers;
using FitLife360.Web.Areas.Admin.Models;
using FitLife360.Web.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class AccountRulesTests
    {
        [TestMethod]
        public void LastUsableAdmin_NeverLosesAccess_WhoeverAsks()
        {
            foreach (var self in new[] { true, false })
            {
                var result = AccountRules.CheckAccessLoss(true, self, 0, "deactivate");
                Assert.AreEqual(OperationErrorKind.Conflict, result.ErrorKind);
                StringAssert.Contains(result.Errors[0], "last active Admin");
            }
        }

        [TestMethod]
        public void OwnAccount_IsRefused_EvenWhenOtherAdminsExist()
        {
            Assert.IsFalse(AccountRules.CheckAccessLoss(true, true, 3, "lock").Succeeded);
        }

        [TestMethod]
        public void OtherAccounts_AreAllowed()
        {
            Assert.IsTrue(AccountRules.CheckAccessLoss(true, false, 1, "deactivate").Succeeded);
            Assert.IsTrue(AccountRules.CheckAccessLoss(false, false, 0, "deactivate").Succeeded);
        }

        [TestMethod]
        public void LockEnd_FollowsTheChoice_AndRefusesUnknownValues()
        {
            var now = new DateTime(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(now.AddHours(1), AccountRules.LockEndUtc(LockDuration.OneHour, now));
            Assert.AreEqual(now.AddDays(1), AccountRules.LockEndUtc(LockDuration.OneDay, now));
            Assert.AreEqual(now.AddDays(7), AccountRules.LockEndUtc(LockDuration.SevenDays, now));
            Assert.AreEqual(AccountRules.IndefiniteLockEndUtc, AccountRules.LockEndUtc(LockDuration.UntilUnlocked, now));
            Assert.IsNull(AccountRules.LockEndUtc(default(LockDuration), now));
        }

        [TestMethod]
        public void KnownRole_AcceptsOnlyTheApplicationsRoles()
        {
            Assert.AreEqual(RoleNames.Admin, AccountRules.KnownRole("admin"));
            Assert.IsNull(AccountRules.KnownRole("Owner"));
            Assert.IsNull(AccountRules.KnownRole(null));
        }

        [TestMethod]
        public void UsersController_IsForAdminsOnly_AndEveryPostChecksTheAntiForgeryToken()
        {
            var type = typeof(UsersController);
            Assert.AreEqual(RoleNames.Admin, type.GetCustomAttribute<FitLifeAuthorizeAttribute>().Roles);

            var actions = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            Assert.IsFalse(actions.Any(a => a.IsDefined(typeof(AllowAnonymousAttribute))));
            foreach (var name in new[] { "Activate", "Deactivate", "Lock", "Unlock", "AddRole", "RemoveRole", "ResetLink" })
            {
                Assert.IsTrue(actions.Single(a => a.Name == name).IsDefined(typeof(HttpPostAttribute)), name + " must be a POST");
            }

            foreach (var post in actions.Where(a => a.IsDefined(typeof(HttpPostAttribute))))
            {
                Assert.IsTrue(post.IsDefined(typeof(ValidateAntiForgeryTokenAttribute)), post.Name + " must check the token");
            }
        }

        [TestMethod]
        public void EveryRoleAndChange_HasItsOwnText()
        {
            Assert.IsTrue(RoleNames.All.All(r => DisplayNames.RoleDescription(r).Length > 0));
            var actions = Enum.GetValues(typeof(AccountAuditAction)).Cast<AccountAuditAction>().ToList();
            Assert.IsTrue(actions.All(a => DisplayNames.Of(a) != a.ToString()));
            Assert.AreEqual(actions.Count, actions.Select(DisplayNames.Of).Distinct().Count());
        }
    }
}
