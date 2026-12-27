using System.ComponentModel.DataAnnotations;
using FitLife360.Services.Wellness;

namespace FitLife360.Web.Models
{
    public class HealthCalculatorViewModel
    {
        [Required(ErrorMessage = "Choose the sex used in the formula.")]
        [EnumDataType(typeof(BiologicalSex))]
        [Display(Name = "Sex (used in the formula)")]
        public BiologicalSex? Sex { get; set; }

        [Required(ErrorMessage = "Enter your age.")]
        [Range(HealthCalculations.MinAge, HealthCalculations.MaxAge, ErrorMessage = "Age must be between {1} and {2}. The formulas are for adults.")]
        [Display(Name = "Age (years)")]
        public int? Age { get; set; }

        [Required(ErrorMessage = "Enter your height.")]
        [Range(HealthCalculations.MinHeightCm, HealthCalculations.MaxHeightCm, ErrorMessage = "Height must be between {1} and {2} cm.")]
        [Display(Name = "Height (cm)")]
        public decimal? HeightCm { get; set; }

        [Required(ErrorMessage = "Enter your weight.")]
        [Range(HealthCalculations.MinWeightKg, HealthCalculations.MaxWeightKg, ErrorMessage = "Weight must be between {1} and {2} kg.")]
        [Display(Name = "Weight (kg)")]
        public decimal? WeightKg { get; set; }

        [Required(ErrorMessage = "Choose an activity level.")]
        [EnumDataType(typeof(ActivityLevel))]
        [Display(Name = "Activity level")]
        public ActivityLevel? Activity { get; set; }

        public HealthEstimate Result { get; set; }
    }
}
