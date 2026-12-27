using System;
using System.Linq;
using FitLife360.Common.Constants;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Common
{
    [TestClass]
    public class RoleNamesTests
    {
        [TestMethod]
        public void All_ContainsAdminTrainerMemberAndFoodEditor()
        {
            CollectionAssert.AreEquivalent(
                new[] { RoleNames.Admin, RoleNames.Trainer, RoleNames.Member, RoleNames.FoodEditor },
                RoleNames.All.ToArray());
        }

        [TestMethod]
        public void All_HasNoDuplicateRoleNames_IgnoringCase()
        {
            var distinct = RoleNames.All.Distinct(StringComparer.OrdinalIgnoreCase).Count();

            Assert.AreEqual(RoleNames.All.Count, distinct);
        }
    }
}
