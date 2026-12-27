using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Security;

namespace FitLife360.Services.Foods
{
    /// <summary>Admin-only, two-person review rules for food health notes.</summary>
    public static class HealthNoteVerificationRules
    {
        public static OperationResult Check(FoodHealthNote note, Actor actor, string verb, IEnumerable<string> historicalContributorIds)
        {
            if (actor == null || !actor.IsAdmin)
            {
                return OperationResult.Forbidden("Only Admins can " + verb + " health notes.");
            }

            if (note == null)
            {
                return OperationResult.NotFound("Note not found.");
            }

            var contributors = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(note.CreatedByUserId)) contributors.Add(note.CreatedByUserId);
            if (!string.IsNullOrEmpty(note.UpdatedByUserId)) contributors.Add(note.UpdatedByUserId);
            foreach (var id in historicalContributorIds ?? Enumerable.Empty<string>())
            {
                if (!string.IsNullOrEmpty(id)) contributors.Add(id);
            }

            if (contributors.Contains(actor.UserId))
            {
                return OperationResult.Forbidden("You wrote or edited health-note content for this food, so a different Admin must review it.");
            }

            if (note.VerificationStatus != VerificationStatus.Unverified)
            {
                return OperationResult.Conflict("Only a note awaiting review can be " + verb + "ed.");
            }

            return note.Food != null && note.Food.Status == FoodStatus.Archived
                ? OperationResult.Conflict("Archived foods cannot be changed.")
                : OperationResult.Success();
        }
    }
}
