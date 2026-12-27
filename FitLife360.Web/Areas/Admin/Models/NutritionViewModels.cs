using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Web.Areas.Admin.Models
{
    /// <summary>
    /// Add/edit a nutrition profile (Step 5). Amounts are entered per 100 g exactly as the cited
    /// source states them; a blank box means "not available in this source" and is stored as nothing.
    /// </summary>
    public class NutritionProfileFormViewModel
    {
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ErrorFields = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("source", nameof(SourceId)),
            new KeyValuePair<string, string>("reference", nameof(SourceReference)),
            new KeyValuePair<string, string>("variety", nameof(FoodVarietyId)),
            new KeyValuePair<string, string>("preparation", nameof(PreparationState)),
            new KeyValuePair<string, string>("Notes", nameof(Notes)),
            new KeyValuePair<string, string>("cannot be negative", nameof(Values)),
            new KeyValuePair<string, string>("decimal places", nameof(Values)),
            new KeyValuePair<string, string>("cannot exceed", nameof(Values)),
            new KeyValuePair<string, string>("nutrient", nameof(Values))
        };

        /// <summary>Set when editing an existing profile; null when adding.</summary>
        public int? ProfileId { get; set; }

        [Required(ErrorMessage = "Choose the source this profile is taken from.")]
        [Display(Name = "Source")]
        public int? SourceId { get; set; }

        [Required(ErrorMessage = "Enter the reference inside the source (e.g. IFCT food code or USDA FDC ID).")]
        [StringLength(100, ErrorMessage = "Source reference can be at most 100 characters.")]
        [Display(Name = "Reference in the source")]
        public string SourceReference { get; set; }

        [Display(Name = "Variety")]
        public int? FoodVarietyId { get; set; }

        [Display(Name = "Preparation state")]
        public PreparationState PreparationState { get; set; }

        [StringLength(1000, ErrorMessage = "Notes can be at most 1000 characters.")]
        [DataType(DataType.MultilineText)]
        public string Notes { get; set; }

        /// <summary>Base64 row version as rendered, for optimistic concurrency.</summary>
        public string RowVersion { get; set; }

        /// <summary>NutrientId → amount per 100 g as typed. Blank/null = not available in the source.</summary>
        public Dictionary<int, decimal?> Values { get; set; } = new Dictionary<int, decimal?>();

        public NutritionProfileInput ToInput()
        {
            return new NutritionProfileInput
            {
                SourceId = SourceId ?? 0,
                SourceReference = SourceReference,
                FoodVarietyId = FoodVarietyId,
                PreparationState = PreparationState,
                Notes = Notes,
                Values = Values ?? new Dictionary<int, decimal?>()
            };
        }

        public byte[] RowVersionBytes()
        {
            return RowVersionTokens.FromBase64(RowVersion);
        }

        public static NutritionProfileFormViewModel From(NutritionProfileEdit profile)
        {
            return new NutritionProfileFormViewModel
            {
                ProfileId = profile.Id,
                SourceId = profile.SourceId,
                SourceReference = profile.SourceReference,
                FoodVarietyId = profile.FoodVarietyId,
                PreparationState = profile.PreparationState,
                Notes = profile.Notes,
                RowVersion = RowVersionTokens.ToBase64(profile.RowVersion),
                Values = profile.Nutrients.ToDictionary(n => n.NutrientId, n => n.Amount)
            };
        }

        public NutritionProfileFormViewModel WithNutrients(IReadOnlyList<NutrientEntry> nutrients)
        {
            Nutrients = nutrients;
            return this;
        }

        public NutritionProfileFormViewModel WithProfileState(FoodStatus foodStatus, VerificationStatus verificationStatus, bool isPrimary)
        {
            FoodStatus = foodStatus;
            VerificationStatus = verificationStatus;
            IsPrimary = isPrimary;
            return this;
        }

        /// <summary>All 27 approved nutrients in display order (6 headline, 11 vitamins, 10 minerals).</summary>
        public IReadOnlyList<NutrientEntry> Nutrients { get; set; } = new List<NutrientEntry>();

        public FoodStatus FoodStatus { get; set; }

        public VerificationStatus VerificationStatus { get; set; }

        public bool IsPrimary { get; set; }

        public IEnumerable<NutrientEntry> CoreNutrients => Nutrients.Where(n => n.Group == NutrientGroup.EnergyAndMacronutrients);

        public IEnumerable<NutrientEntry> Vitamins => Nutrients.Where(n => n.Group == NutrientGroup.Vitamin);

        public IEnumerable<NutrientEntry> Minerals => Nutrients.Where(n => n.Group == NutrientGroup.Mineral);

        public int EnteredCount => Values.Values.Count(v => v.HasValue);
    }

    /// <summary>The Admin-only verification queue (profiles waiting for a second-person review).</summary>
    public class VerificationQueueViewModel
    {
        public IReadOnlyList<VerificationQueueItem> Items { get; set; } = new List<VerificationQueueItem>();

        public int AwaitingCount => Items.Count;

        public int VerifiableCount => Items.Count(i => i.CanVerify);
    }

    /// <summary>The full add/edit nutrition profile page (form + lookups for the selects).</summary>
    public class NutritionProfileFormPageViewModel
    {
        public int FoodId { get; set; }

        public string FoodName { get; set; }

        public bool IsArchived { get; set; }

        public NutritionProfileFormViewModel Form { get; set; }

        public IReadOnlyList<SourceOption> Sources { get; set; } = new List<SourceOption>();

        public IReadOnlyList<FoodVarietyRow> Varieties { get; set; } = new List<FoodVarietyRow>();

        /// <summary>True when the save was refused because someone else changed the profile first.</summary>
        public bool ConflictDetected { get; set; }

        public bool IsEditing => Form != null && Form.ProfileId.HasValue;
    }

    /// <summary>A single profile opened from the verification queue for review.</summary>
    public class NutritionReviewViewModel
    {
        public NutritionProfileEdit Profile { get; set; }

        public IReadOnlyList<ProfileHistoryItem> History { get; set; } = new List<ProfileHistoryItem>();
    }
}
