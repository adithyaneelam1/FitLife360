using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;

namespace FitLife360.Services.Nutrition
{
    /// <summary>
    /// Nutrition profiles: one cited source per profile, values per 100 g, and the two-person
    /// verification workflow (an Admin who did not enter or edit the profile verifies it).
    /// Every state change is written to NutritionProfileHistory and the food audit log.
    /// </summary>
    public class NutritionProfileService : ServiceBase, INutritionProfileService
    {
        public NutritionProfileService(FitLife360DbContext db)
            : base(db)
        {
        }

        public async Task<OperationResult<int>> CreateAsync(int foodId, NutritionProfileInput input, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return OperationResult<int>.From(auth);
            }

            var food = await Db.Foods.SingleOrDefaultAsync(f => f.Id == foodId);
            if (food == null)
            {
                return OperationResult<int>.NotFound("Food not found.");
            }

            if (food.Status == FoodStatus.Archived)
            {
                return OperationResult<int>.Conflict("Archived foods cannot be edited. Restore the food first.");
            }

            var validation = await ValidateAsync(foodId, input);
            if (validation.Errors.Count > 0)
            {
                return OperationResult<int>.Invalid(validation.Errors);
            }

            var profile = new NutritionProfile
            {
                Food = food,
                FoodId = food.Id,
                FoodVarietyId = input.FoodVarietyId,
                SourceId = input.SourceId,
                SourceReference = TextNormalizer.Clean(input.SourceReference),
                PreparationState = input.PreparationState,
                Notes = TextNormalizer.Clean(input.Notes),
                VerificationStatus = VerificationStatus.Unverified,
                IsPrimary = false,
                CreatedByUserId = actor.UserId,
                UpdatedByUserId = actor.UserId
            };

            foreach (var value in validation.Values)
            {
                profile.Values.Add(new NutrientValue { NutrientId = value.Key, Amount = value.Value });
            }

            AddHistory(profile, NutritionProfileAction.Created, VerificationStatus.Unverified, VerificationStatus.Unverified, actor,
                validation.Values.Count + " value(s) entered from " + validation.SourceShortName + " (" + profile.SourceReference + ").");
            Db.NutritionProfiles.Add(profile);
            Touch(food, actor);
            Audit(food, FoodAuditAction.NutritionProfileCreated, actor, validation.SourceShortName + " " + profile.SourceReference);

            var saved = await SaveAsync();
            return saved.Succeeded ? OperationResult<int>.Success(profile.Id) : OperationResult<int>.From(saved);
        }

        public async Task<OperationResult> UpdateAsync(int profileId, NutritionProfileInput input, byte[] rowVersion, Actor actor)
        {
            var auth = RequireContentEditor(actor);
            if (!auth.Succeeded)
            {
                return auth;
            }

            var profile = await Db.NutritionProfiles.Include(p => p.Values).Include(p => p.Food).SingleOrDefaultAsync(p => p.Id == profileId);
            if (profile == null)
            {
                return OperationResult.NotFound("Nutrition profile not found.");
            }

            if (profile.Food.Status == FoodStatus.Archived)
            {
                return OperationResult.Conflict("Archived foods cannot be edited. Restore the food first.");
            }

            var validation = await ValidateAsync(profile.FoodId, input);
            if (validation.Errors.Count > 0)
            {
                return OperationResult.Invalid(validation.Errors);
            }

            ExpectRowVersion(profile, rowVersion);

            var before = profile.VerificationStatus;
            profile.SourceId = input.SourceId;
            profile.SourceReference = TextNormalizer.Clean(input.SourceReference);
            profile.FoodVarietyId = input.FoodVarietyId;
            profile.PreparationState = input.PreparationState;
            profile.Notes = TextNormalizer.Clean(input.Notes);
            profile.UpdatedByUserId = actor.UserId;

            // Update in place (composite key NutritionProfileId + NutrientId): change, remove, add.
            foreach (var existing in profile.Values.ToList())
            {
                if (validation.Values.TryGetValue(existing.NutrientId, out var amount))
                {
                    existing.Amount = amount;
                }
                else
                {
                    Db.NutrientValues.Remove(existing);
                }
            }

            var existingIds = new HashSet<int>(profile.Values.Select(v => v.NutrientId));
            foreach (var value in validation.Values.Where(v => !existingIds.Contains(v.Key)))
            {
                Db.NutrientValues.Add(new NutrientValue { NutritionProfile = profile, NutritionProfileId = profile.Id, NutrientId = value.Key, Amount = value.Value });
            }

            // Any edit invalidates a previous review. A primary profile stays primary but is no
            // longer verified, so the food drops out of public pages until re-verified.
            profile.VerificationStatus = VerificationStatus.Unverified;
            profile.VerifiedByUserId = null;
            profile.VerifiedAtUtc = null;

            var action = before == VerificationStatus.Verified ? NutritionProfileAction.VerificationReset : NutritionProfileAction.Edited;
            AddHistory(profile, action, before, VerificationStatus.Unverified, actor,
                validation.Values.Count + " value(s) from " + validation.SourceShortName + " (" + profile.SourceReference + ")." +
                (before == VerificationStatus.Verified ? " Previous verification cleared." : string.Empty));
            Touch(profile.Food, actor);
            Audit(profile.Food, FoodAuditAction.NutritionProfileUpdated, actor, validation.SourceShortName + " " + profile.SourceReference);
            return await SaveAsync();
        }

        public async Task<OperationResult> VerifyAsync(int profileId, byte[] rowVersion, string note, Actor actor)
        {
            var profile = await LoadForReviewAsync(profileId);
            if (profile == null)
            {
                return actor != null && actor.IsAdmin
                    ? OperationResult.NotFound("Nutrition profile not found.")
                    : OperationResult.Forbidden("Only Admins can verify nutrition profiles.");
            }

            var contributors = VerificationRules.Contributors(profile.CreatedByUserId, profile.UpdatedByUserId, profile.History);
            var check = VerificationRules.CanVerify(actor, profile.VerificationStatus, contributors, profile.Values.Count);
            if (!check.Succeeded)
            {
                return check;
            }

            if (profile.Food.Status == FoodStatus.Archived)
            {
                return OperationResult.Conflict("Archived foods cannot be changed.");
            }

            ExpectRowVersion(profile, rowVersion);

            var before = profile.VerificationStatus;
            profile.VerificationStatus = VerificationStatus.Verified;
            profile.VerifiedByUserId = actor.UserId;
            profile.VerifiedAtUtc = DateTime.UtcNow;

            // First verified profile of a food becomes its primary (public) profile automatically.
            var hasOtherVerifiedPrimary = await Db.NutritionProfiles.AnyAsync(p =>
                p.FoodId == profile.FoodId && p.Id != profile.Id && p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified);
            if (!hasOtherVerifiedPrimary && !profile.IsPrimary)
            {
                await ClearPrimaryAsync(profile.FoodId, profile.Id);
                profile.IsPrimary = true;
            }

            AddHistory(profile, NutritionProfileAction.Verified, before, VerificationStatus.Verified, actor, TextNormalizer.Truncate(TextNormalizer.Clean(note), 1000));
            Audit(profile.Food, FoodAuditAction.NutritionProfileVerified, actor, profile.Source.ShortName + " " + profile.SourceReference);
            return await SaveAsync();
        }

        public async Task<OperationResult> RejectAsync(int profileId, byte[] rowVersion, string note, Actor actor)
        {
            var profile = await LoadForReviewAsync(profileId);
            if (profile == null)
            {
                return actor != null && actor.IsAdmin
                    ? OperationResult.NotFound("Nutrition profile not found.")
                    : OperationResult.Forbidden("Only Admins can reject nutrition profiles.");
            }

            var contributors = VerificationRules.Contributors(profile.CreatedByUserId, profile.UpdatedByUserId, profile.History);
            var check = VerificationRules.CanReject(actor, profile.VerificationStatus, contributors, note);
            if (!check.Succeeded)
            {
                return check;
            }

            ExpectRowVersion(profile, rowVersion);

            var before = profile.VerificationStatus;
            profile.VerificationStatus = VerificationStatus.Rejected;
            profile.VerifiedByUserId = null;
            profile.VerifiedAtUtc = null;
            profile.IsPrimary = false;

            AddHistory(profile, NutritionProfileAction.Rejected, before, VerificationStatus.Rejected, actor, TextNormalizer.Truncate(TextNormalizer.Clean(note), 1000));
            Audit(profile.Food, FoodAuditAction.NutritionProfileRejected, actor, profile.Source.ShortName + " " + profile.SourceReference);
            return await SaveAsync();
        }

        public async Task<OperationResult> SetPrimaryAsync(int profileId, Actor actor)
        {
            var auth = RequireAdmin(actor, "choose the primary nutrition profile");
            if (!auth.Succeeded)
            {
                return auth;
            }

            var profile = await Db.NutritionProfiles.Include(p => p.Food).Include(p => p.Source).SingleOrDefaultAsync(p => p.Id == profileId);
            if (profile == null)
            {
                return OperationResult.NotFound("Nutrition profile not found.");
            }

            if (profile.VerificationStatus != VerificationStatus.Verified)
            {
                return OperationResult.Invalid("Only a verified profile can be shown publicly as the primary profile.");
            }

            if (profile.IsPrimary)
            {
                return OperationResult.Success();
            }

            await ClearPrimaryAsync(profile.FoodId, profile.Id);
            profile.IsPrimary = true;
            Audit(profile.Food, FoodAuditAction.PrimaryProfileChanged, actor, profile.Source.ShortName + " " + profile.SourceReference);
            return await SaveAsync();
        }

        public async Task<IReadOnlyList<ProfileHistoryItem>> GetHistoryAsync(int profileId)
        {
            return await Db.NutritionProfileHistory.AsNoTracking()
                .Where(h => h.NutritionProfileId == profileId)
                .OrderBy(h => h.OccurredAtUtc).ThenBy(h => h.Id)
                .Select(h => new ProfileHistoryItem
                {
                    Action = h.Action,
                    StatusBefore = h.StatusBefore,
                    StatusAfter = h.StatusAfter,
                    UserId = h.UserId,
                    UserDisplayName = h.UserDisplayName,
                    OccurredAtUtc = h.OccurredAtUtc,
                    Note = h.Note
                })
                .ToListAsync();
        }

        public async Task<IReadOnlyList<VerificationQueueItem>> GetVerificationQueueAsync(Actor actor)
        {
            var pending = await Db.NutritionProfiles.AsNoTracking()
                .Where(p => p.VerificationStatus == VerificationStatus.Unverified && p.Food.Status != FoodStatus.Archived)
                .OrderBy(p => p.UpdatedAtUtc ?? p.CreatedAtUtc)
                .Select(p => new
                {
                    p.Id,
                    p.FoodId,
                    FoodName = p.Food.Name,
                    Source = p.Source.ShortName,
                    p.SourceReference,
                    Variety = p.FoodVariety.Name,
                    ValueCount = p.Values.Count(),
                    Changed = p.UpdatedAtUtc ?? p.CreatedAtUtc,
                    p.CreatedByUserId,
                    p.UpdatedByUserId,
                    History = p.History.Select(h => new { h.Action, h.UserId })
                })
                .ToListAsync();

            return pending.Select(p =>
            {
                var history = p.History.Select(h => new NutritionProfileHistoryEntry { Action = h.Action, UserId = h.UserId });
                var contributors = VerificationRules.Contributors(p.CreatedByUserId, p.UpdatedByUserId, history);
                var check = VerificationRules.CanVerify(actor, VerificationStatus.Unverified, contributors, p.ValueCount);
                return new VerificationQueueItem
                {
                    ProfileId = p.Id,
                    FoodId = p.FoodId,
                    FoodName = p.FoodName,
                    SourceShortName = p.Source,
                    SourceReference = p.SourceReference,
                    VarietyName = p.Variety,
                    ValueCount = p.ValueCount,
                    LastChangedUtc = p.Changed,
                    CanVerify = check.Succeeded,
                    CannotVerifyReason = check.Succeeded ? null : string.Join(" ", check.Errors)
                };
            }).ToList();
        }

        // ---------------------------------------------------------------------

        /// <summary>Profiles of one food, primary first then newest: read-only list for the editor.</summary>
        public async Task<IReadOnlyList<NutritionProfileRow>> GetProfilesForFoodAsync(int foodId)
        {
            return await Db.NutritionProfiles.AsNoTracking()
                .Where(p => p.FoodId == foodId)
                .OrderByDescending(p => p.IsPrimary).ThenByDescending(p => p.UpdatedAtUtc ?? p.CreatedAtUtc)
                .Select(p => new NutritionProfileRow
                {
                    Id = p.Id,
                    SourceId = p.SourceId,
                    SourceShortName = p.Source.ShortName,
                    SourceReference = p.SourceReference,
                    FoodVarietyId = p.FoodVarietyId,
                    VarietyName = p.FoodVariety.Name,
                    PreparationState = p.PreparationState,
                    VerificationStatus = p.VerificationStatus,
                    IsPrimary = p.IsPrimary,
                    Notes = p.Notes,
                    ValueCount = p.Values.Count(),
                    CreatedByUserId = p.CreatedByUserId,
                    UpdatedByUserId = p.UpdatedByUserId,
                    CreatedAtUtc = p.CreatedAtUtc,
                    UpdatedAtUtc = p.UpdatedAtUtc,
                    VerifiedByUserId = p.VerifiedByUserId,
                    VerifiedAtUtc = p.VerifiedAtUtc,
                    RowVersion = p.RowVersion
                })
                .ToListAsync();
        }

        /// <summary>One profile with all active nutrients for editing; null when it does not exist.</summary>
        public async Task<NutritionProfileEdit> GetForEditAsync(int profileId)
        {
            var profile = await Db.NutritionProfiles.AsNoTracking()
                .Where(p => p.Id == profileId)
                .Select(p => new NutritionProfileEdit
                {
                    Id = p.Id,
                    FoodId = p.FoodId,
                    FoodName = p.Food.Name,
                    FoodStatus = p.Food.Status,
                    SourceId = p.SourceId,
                    SourceReference = p.SourceReference,
                    FoodVarietyId = p.FoodVarietyId,
                    PreparationState = p.PreparationState,
                    Notes = p.Notes,
                    VerificationStatus = p.VerificationStatus,
                    IsPrimary = p.IsPrimary,
                    RowVersion = p.RowVersion
                })
                .SingleOrDefaultAsync();

            if (profile == null)
            {
                return null;
            }

            var amounts = await Db.NutrientValues.AsNoTracking()
                .Where(v => v.NutritionProfileId == profileId)
                .ToDictionaryAsync(v => v.NutrientId, v => v.Amount);

            profile.Nutrients = await Db.Nutrients.AsNoTracking()
                .Where(n => n.IsActive)
                .OrderBy(n => n.SortOrder).ThenBy(n => n.Name)
                .Select(n => new NutrientEntry
                {
                    NutrientId = n.Id,
                    Code = n.Code,
                    Name = n.Name,
                    Unit = n.Unit,
                    Group = n.Group,
                    IsCore = n.IsCore,
                    SortOrder = n.SortOrder
                })
                .ToListAsync();

            foreach (var nutrient in profile.Nutrients)
            {
                // Missing row stays null: "not available in the source", never zero.
                nutrient.Amount = amounts.TryGetValue(nutrient.NutrientId, out var amount) ? amount : (decimal?)null;
            }

            return profile;
        }

        private Task<NutritionProfile> LoadForReviewAsync(int profileId)
        {
            return Db.NutritionProfiles
                .Include(p => p.History)
                .Include(p => p.Values)
                .Include(p => p.Food)
                .Include(p => p.Source)
                .SingleOrDefaultAsync(p => p.Id == profileId);
        }

        private async Task ClearPrimaryAsync(int foodId, int exceptProfileId)
        {
            var others = await Db.NutritionProfiles.Where(p => p.FoodId == foodId && p.Id != exceptProfileId && p.IsPrimary).ToListAsync();
            foreach (var other in others)
            {
                other.IsPrimary = false;
            }
        }

        private void AddHistory(NutritionProfile profile, NutritionProfileAction action, VerificationStatus before, VerificationStatus after, Actor actor, string note)
        {
            Db.NutritionProfileHistory.Add(new NutritionProfileHistoryEntry
            {
                NutritionProfile = profile,
                NutritionProfileId = profile.Id,
                Action = action,
                StatusBefore = before,
                StatusAfter = after,
                UserId = actor.UserId,
                UserDisplayName = TextNormalizer.Truncate(actor.DisplayName, 150),
                OccurredAtUtc = DateTime.UtcNow,
                Note = note
            });
        }

        private sealed class ValidatedProfile
        {
            public List<string> Errors { get; } = new List<string>();

            public Dictionary<int, decimal> Values { get; } = new Dictionary<int, decimal>();

            public string SourceShortName { get; set; }
        }

        private async Task<ValidatedProfile> ValidateAsync(int foodId, NutritionProfileInput input)
        {
            var result = new ValidatedProfile();
            if (input == null)
            {
                result.Errors.Add("Nutrition details are required.");
                return result;
            }

            var source = await Db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.Id == input.SourceId && s.IsActive);
            if (source == null)
            {
                result.Errors.Add("Choose an active source. Every nutrition profile must cite one.");
            }
            else
            {
                result.SourceShortName = source.ShortName;
            }

            var reference = TextNormalizer.Clean(input.SourceReference);
            if (reference == null)
            {
                result.Errors.Add("Enter the reference inside the source (e.g. IFCT food code or USDA FDC ID).");
            }
            else if (reference.Length > 100)
            {
                result.Errors.Add("Source reference can be at most 100 characters.");
            }

            if ((TextNormalizer.Clean(input.Notes) ?? string.Empty).Length > 1000)
            {
                result.Errors.Add("Notes can be at most 1000 characters.");
            }

            if (!Enum.IsDefined(typeof(PreparationState), input.PreparationState))
            {
                result.Errors.Add("Choose a valid preparation state.");
            }

            if (input.FoodVarietyId.HasValue &&
                !await Db.FoodVarieties.AnyAsync(v => v.Id == input.FoodVarietyId.Value && v.FoodId == foodId))
            {
                result.Errors.Add("The selected variety does not belong to this food.");
            }

            var entered = (input.Values ?? new Dictionary<int, decimal?>()).Where(kv => kv.Value.HasValue).ToList();
            if (entered.Count > 0)
            {
                var ids = entered.Select(kv => kv.Key).ToList();
                var nutrients = await Db.Nutrients.AsNoTracking().Where(n => ids.Contains(n.Id)).ToDictionaryAsync(n => n.Id);
                foreach (var kv in entered)
                {
                    if (!nutrients.TryGetValue(kv.Key, out var nutrient) || !nutrient.IsActive)
                    {
                        result.Errors.Add("Unknown or inactive nutrient (id " + kv.Key + ").");
                        continue;
                    }

                    var error = NutrientValueRules.Validate(nutrient.Name, nutrient.Unit, kv.Value.Value);
                    if (error != null)
                    {
                        result.Errors.Add(error);
                        continue;
                    }

                    result.Values[kv.Key] = kv.Value.Value;
                }
            }

            return result;
        }
    }
}
