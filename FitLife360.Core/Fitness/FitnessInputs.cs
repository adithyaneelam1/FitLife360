using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Fitness
{
    // These rules are checked twice from one definition: by MVC when a form is posted, and by the
    // fitness services before anything is saved.

    /// <summary>A full http or https address (the built-in [Url] also accepts ftp).</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class HttpUrlAttribute : ValidationAttribute
    {
        public HttpUrlAttribute()
            : base("{0} must be a full http(s) address.")
        {
        }

        public override bool IsValid(object value)
        {
            var text = (value as string)?.Trim();
            return string.IsNullOrEmpty(text) ||
                   (Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
        }
    }

    public class GymInput
    {
        [Required, StringLength(150)]
        [Display(Name = "Gym name")]
        public string Name { get; set; }

        [StringLength(4000)]
        public string Description { get; set; }

        [Required, StringLength(250)]
        [Display(Name = "Address")]
        public string AddressLine { get; set; }

        [Required, StringLength(100)]
        public string City { get; set; }

        [Required, StringLength(100)]
        public string State { get; set; }

        [RegularExpression(@"^\s*[1-9][0-9]{5}\s*$", ErrorMessage = "PIN code must be 6 digits.")]
        [Display(Name = "PIN code")]
        public string PostalCode { get; set; }

        [RegularExpression(@"^\s*\+?[0-9][0-9 \-]{6,18}[0-9]\s*$", ErrorMessage = "Enter a valid phone number.")]
        [Display(Name = "Public phone")]
        public string Phone { get; set; }

        [EmailAddress, StringLength(256)]
        [Display(Name = "Public email")]
        public string Email { get; set; }

        [HttpUrl, StringLength(500)]
        [Display(Name = "Website")]
        public string WebsiteUrl { get; set; }

        [StringLength(500)]
        [Display(Name = "Opening hours")]
        public string OpeningHours { get; set; }

        /// <summary>Base64 row version of the record the form was opened with; required for updates.</summary>
        public string RowVersion { get; set; }
    }

    public class MembershipPlanInput : IValidatableObject
    {
        public const double MaxPrice = 1000000;

        [Required, StringLength(100)]
        [Display(Name = "Plan name")]
        public string Name { get; set; }

        [StringLength(1000)]
        public string Description { get; set; }

        [Required, Range(1, 36, ErrorMessage = "Duration must be between 1 and 36 months.")]
        [Display(Name = "Duration (months)")]
        public int? DurationMonths { get; set; }

        [Required, Range(0, MaxPrice, ErrorMessage = "Price must be between ₹0 and ₹10,00,000.")]
        [Display(Name = "Price (₹)")]
        public decimal? Price { get; set; }

        public string RowVersion { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Price.HasValue && decimal.Round(Price.Value, 2) != Price.Value)
            {
                yield return new ValidationResult("Price can have at most 2 decimal places.", new[] { nameof(Price) });
            }
        }
    }

    public class TrainerInput
    {
        [Required, StringLength(150)]
        [Display(Name = "Public name")]
        public string DisplayName { get; set; }

        [Required, StringLength(4000)]
        [Display(Name = "About you")]
        public string Bio { get; set; }

        [Required, StringLength(500)]
        public string Specialties { get; set; }

        [StringLength(1000)]
        public string Certifications { get; set; }

        [Range(0, 60, ErrorMessage = "Years of experience must be between 0 and 60.")]
        [Display(Name = "Years of experience")]
        public int? YearsOfExperience { get; set; }

        [Required, StringLength(100)]
        public string City { get; set; }

        [Display(Name = "Gym where you work")]
        public int? GymId { get; set; }

        /// <summary>Empty when the profile is created.</summary>
        public string RowVersion { get; set; }
    }

    public class ExerciseInput
    {
        [Required, StringLength(150)]
        public string Name { get; set; }

        [Required, StringLength(4000)]
        public string Instructions { get; set; }

        [StringLength(2000)]
        [Display(Name = "Safety notes")]
        public string SafetyNotes { get; set; }

        [Required, EnumDataType(typeof(MuscleGroup))]
        [Display(Name = "Main muscle group")]
        public MuscleGroup? PrimaryMuscleGroup { get; set; }

        [Required, EnumDataType(typeof(ExerciseEquipment))]
        public ExerciseEquipment? Equipment { get; set; }

        [Required, EnumDataType(typeof(DifficultyLevel))]
        public DifficultyLevel? Difficulty { get; set; }

        [HttpUrl, StringLength(500)]
        [Display(Name = "Video link")]
        public string VideoUrl { get; set; }

        public string RowVersion { get; set; }
    }

    public class WorkoutPlanInput
    {
        [Required, StringLength(150)]
        [Display(Name = "Plan name")]
        public string Name { get; set; }

        [Required, StringLength(4000)]
        public string Description { get; set; }

        [Required, EnumDataType(typeof(WorkoutGoal))]
        public WorkoutGoal? Goal { get; set; }

        [Required, EnumDataType(typeof(DifficultyLevel))]
        public DifficultyLevel? Difficulty { get; set; }

        [Required, Range(1, 52, ErrorMessage = "Length must be between 1 and 52 weeks.")]
        [Display(Name = "Length (weeks)")]
        public int? DurationWeeks { get; set; }

        [Required, Range(1, 7, ErrorMessage = "Days per week must be between 1 and 7.")]
        [Display(Name = "Days per week")]
        public int? DaysPerWeek { get; set; }

        public string RowVersion { get; set; }
    }

    public class PlanExerciseInput : IValidatableObject
    {
        [Required]
        [Display(Name = "Exercise")]
        public int? ExerciseId { get; set; }

        [Required, Range(1, 7)]
        [Display(Name = "Day")]
        public int? DayNumber { get; set; }

        [Required, Range(1, 20, ErrorMessage = "Sets must be between 1 and 20.")]
        public int? Sets { get; set; }

        [RegularExpression(@"^\s*[1-9][0-9]{0,2}(\s*-\s*[1-9][0-9]{0,2})?\s*$", ErrorMessage = "Reps must be a number or a range such as 8-12.")]
        public string Reps { get; set; }

        [Range(5, 7200, ErrorMessage = "Time must be between 5 and 7200 seconds.")]
        [Display(Name = "Time (sec)")]
        public int? DurationSeconds { get; set; }

        [Range(0, 900, ErrorMessage = "Rest must be between 0 and 900 seconds.")]
        [Display(Name = "Rest (sec)")]
        public int? RestSeconds { get; set; }

        [StringLength(500)]
        public string Notes { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(Reps) == !DurationSeconds.HasValue)
            {
                yield return new ValidationResult("Enter either reps or time, not both.", new[] { nameof(Reps) });
            }
        }
    }
}
