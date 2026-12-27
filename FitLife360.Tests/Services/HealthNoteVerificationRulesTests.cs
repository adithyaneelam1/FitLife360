using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;
using FitLife360.Services.Foods;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class HealthNoteVerificationRulesTests
    {
        private static readonly Actor Admin = new Actor("reviewer", "Review Admin", new[] { RoleNames.Admin });
        private static readonly Actor Editor = new Actor("editor", "Editor", new[] { RoleNames.FoodEditor });

        [TestMethod]
        public void Check_BlocksContributorFoundOnlyInHistoricalAudit()
        {
            var note = new FoodHealthNote
            {
                CreatedByUserId = "first-editor",
                UpdatedByUserId = "current-editor",
                VerificationStatus = VerificationStatus.Unverified,
                Food = new Food { Status = FoodStatus.Draft }
            };

            var result = HealthNoteVerificationRules.Check(note,
                new Actor("previous-editor", "Previous Editor", new[] { RoleNames.Admin }),
                "verify", new[] { "first-editor", "previous-editor", "current-editor" });

            Assert.AreEqual(OperationErrorKind.Forbidden, result.ErrorKind);
        }

        [TestMethod]
        public void Check_AllowsDifferentAdmin_AndRejectsNonAdmin()
        {
            var note = new FoodHealthNote
            {
                CreatedByUserId = "editor",
                UpdatedByUserId = "editor",
                VerificationStatus = VerificationStatus.Unverified,
                Food = new Food { Status = FoodStatus.Draft }
            };

            Assert.IsTrue(HealthNoteVerificationRules.Check(note, Admin, "verify", new[] { "editor" }).Succeeded);
            Assert.AreEqual(OperationErrorKind.Forbidden,
                HealthNoteVerificationRules.Check(note, Editor, "verify", new[] { "editor" }).ErrorKind);
        }

        [TestMethod]
        public void Check_OnlyAllowsUnverifiedNotesAndRejectsArchivedFood()
        {
            var note = new FoodHealthNote
            {
                VerificationStatus = VerificationStatus.Verified,
                Food = new Food { Status = FoodStatus.Draft }
            };
            Assert.AreEqual(OperationErrorKind.Conflict, HealthNoteVerificationRules.Check(note, Admin, "verify", null).ErrorKind);

            note.VerificationStatus = VerificationStatus.Unverified;
            note.Food.Status = FoodStatus.Archived;
            Assert.AreEqual(OperationErrorKind.Conflict, HealthNoteVerificationRules.Check(note, Admin, "reject", null).ErrorKind);
        }
    }
}
