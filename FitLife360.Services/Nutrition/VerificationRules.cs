using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;

namespace FitLife360.Services.Nutrition
{
    /// <summary>
    /// Two-person rule: only an Admin may verify or reject, and never anyone who entered or edited
    /// the profile (taken from CreatedBy/UpdatedBy AND the full history, so earlier editors count too).
    /// </summary>
    public static class VerificationRules
    {
        public const string ContributorMessage =
            "You entered or edited this nutrition profile, so a different Admin must verify it.";

        private static readonly NutritionProfileAction[] ContributionActions =
        {
            NutritionProfileAction.Created,
            NutritionProfileAction.Edited,
            NutritionProfileAction.VerificationReset
        };

        public static ISet<string> Contributors(string createdByUserId, string updatedByUserId, IEnumerable<NutritionProfileHistoryEntry> history)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(createdByUserId))
            {
                set.Add(createdByUserId);
            }

            if (!string.IsNullOrEmpty(updatedByUserId))
            {
                set.Add(updatedByUserId);
            }

            foreach (var entry in history ?? Enumerable.Empty<NutritionProfileHistoryEntry>())
            {
                if (ContributionActions.Contains(entry.Action) && !string.IsNullOrEmpty(entry.UserId))
                {
                    set.Add(entry.UserId);
                }
            }

            return set;
        }

        public static OperationResult CanVerify(Actor actor, VerificationStatus status, ISet<string> contributors, int valueCount)
        {
            var common = CheckReviewer(actor, contributors, "verify");
            if (!common.Succeeded)
            {
                return common;
            }

            if (status == VerificationStatus.Verified)
            {
                return OperationResult.Conflict("This nutrition profile is already verified.");
            }

            if (status == VerificationStatus.Rejected)
            {
                return OperationResult.Conflict("This profile was rejected. It must be corrected (edited) before it can be verified.");
            }

            if (valueCount == 0)
            {
                return OperationResult.Invalid("A nutrition profile without any nutrient values cannot be verified.");
            }

            return OperationResult.Success();
        }

        public static OperationResult CanReject(Actor actor, VerificationStatus status, ISet<string> contributors, string note)
        {
            var common = CheckReviewer(actor, contributors, "reject");
            if (!common.Succeeded)
            {
                return common;
            }

            if (status != VerificationStatus.Unverified)
            {
                return OperationResult.Conflict("Only a profile awaiting verification can be rejected.");
            }

            if (string.IsNullOrWhiteSpace(note))
            {
                return OperationResult.Invalid("Explain what is wrong so the editor can correct it.");
            }

            return OperationResult.Success();
        }

        private static OperationResult CheckReviewer(Actor actor, ISet<string> contributors, string verb)
        {
            if (actor == null || !actor.IsAdmin)
            {
                return OperationResult.Forbidden("Only Admins can " + verb + " nutrition profiles.");
            }

            if (contributors.Contains(actor.UserId))
            {
                return OperationResult.Forbidden(ContributorMessage);
            }

            return OperationResult.Success();
        }
    }
}
