using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;

namespace FitLife360.Core.Wellness
{
    // Checked twice from one definition, like the fitness inputs: by MVC and by the services.

    public class YogaClassInput : IValidatableObject
    {
        [Required, StringLength(150)]
        public string Title { get; set; }

        [Required, StringLength(4000)]
        public string Description { get; set; }

        [Required, EnumDataType(typeof(YogaStyle))]
        public YogaStyle? Style { get; set; }

        [Required, EnumDataType(typeof(DifficultyLevel))]
        [Display(Name = "Level")]
        public DifficultyLevel? Difficulty { get; set; }

        /// <summary>India time, as typed.</summary>
        [Required]
        [Display(Name = "Start (India time)")]
        public DateTime? StartsAt { get; set; }

        [Required, Range(15, 240, ErrorMessage = "Duration must be between 15 and 240 minutes.")]
        [Display(Name = "Duration (minutes)")]
        public int? DurationMinutes { get; set; }

        [Required, Range(1, 500, ErrorMessage = "Places must be between 1 and 500.")]
        [Display(Name = "Places")]
        public int? Capacity { get; set; }

        [Required, Range(0, 100000.0, ErrorMessage = "Price must be between ₹0 and ₹1,00,000.")]
        [Display(Name = "Price (₹)")]
        public decimal? Price { get; set; }

        [Display(Name = "Online class")]
        public bool IsOnline { get; set; }

        [StringLength(250)]
        [Display(Name = "Address")]
        public string Location { get; set; }

        [HttpUrl, StringLength(500)]
        [Display(Name = "Online meeting link")]
        public string MeetingUrl { get; set; }

        public string RowVersion { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Price.HasValue && decimal.Round(Price.Value, 2) != Price.Value)
            {
                yield return new ValidationResult("Price can have at most 2 decimal places.", new[] { nameof(Price) });
            }

            if (IsOnline && string.IsNullOrWhiteSpace(MeetingUrl))
            {
                yield return new ValidationResult("Online classes need a meeting link.", new[] { nameof(MeetingUrl) });
            }

            if (!IsOnline && string.IsNullOrWhiteSpace(Location))
            {
                yield return new ValidationResult("Classes in person need an address.", new[] { nameof(Location) });
            }
        }
    }

    public class WellnessContentInput : IValidatableObject
    {
        [Required, EnumDataType(typeof(WellnessContentType))]
        public WellnessContentType? Type { get; set; }

        [Required, StringLength(150)]
        public string Title { get; set; }

        [Required, StringLength(300)]
        public string Summary { get; set; }

        [Required, StringLength(20000)]
        [Display(Name = "Text")]
        public string Body { get; set; }

        [StringLength(2000)]
        [Display(Name = "Safety notes")]
        public string SafetyNotes { get; set; }

        [StringLength(2000)]
        public string Sources { get; set; }

        [HttpUrl, StringLength(500)]
        [Display(Name = "Audio or video link")]
        public string MediaUrl { get; set; }

        [Range(1, 120, ErrorMessage = "Length must be between 1 and 120 minutes.")]
        [Display(Name = "Length (minutes)")]
        public int? DurationMinutes { get; set; }

        [Range(1, 20, ErrorMessage = "Breathe in must be between 1 and 20 seconds.")]
        [Display(Name = "Breathe in (sec)")]
        public int? InhaleSeconds { get; set; }

        [Range(0, 20, ErrorMessage = "Hold must be between 0 and 20 seconds.")]
        [Display(Name = "Hold (sec)")]
        public int? HoldSeconds { get; set; }

        [Range(1, 20, ErrorMessage = "Breathe out must be between 1 and 20 seconds.")]
        [Display(Name = "Breathe out (sec)")]
        public int? ExhaleSeconds { get; set; }

        [Range(0, 20, ErrorMessage = "Hold after breathing out must be between 0 and 20 seconds.")]
        [Display(Name = "Hold again (sec)")]
        public int? HoldAfterExhaleSeconds { get; set; }

        [Range(1, 50, ErrorMessage = "Rounds must be between 1 and 50.")]
        public int? Rounds { get; set; }

        public string RowVersion { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Type == WellnessContentType.Article && string.IsNullOrWhiteSpace(Sources))
            {
                yield return new ValidationResult("Articles must name their sources.", new[] { nameof(Sources) });
            }

            if (Type == WellnessContentType.Meditation && !DurationMinutes.HasValue)
            {
                yield return new ValidationResult("Meditations need a length.", new[] { nameof(DurationMinutes) });
            }

            if (Type == WellnessContentType.Breathing && !(InhaleSeconds.HasValue && ExhaleSeconds.HasValue && Rounds.HasValue))
            {
                yield return new ValidationResult("Breathing exercises need breathe in, breathe out and rounds.", new[] { nameof(InhaleSeconds) });
            }
        }
    }
}
