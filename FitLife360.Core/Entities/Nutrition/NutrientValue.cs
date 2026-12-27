namespace FitLife360.Core.Entities.Nutrition
{
    /// <summary>Amount of one nutrient per 100 g edible portion, exactly as stated by the profile's source.</summary>
    public class NutrientValue
    {
        public int NutritionProfileId { get; set; }

        public virtual NutritionProfile NutritionProfile { get; set; }

        public int NutrientId { get; set; }

        public virtual Nutrient Nutrient { get; set; }

        /// <summary>In the nutrient's unit; decimal(10,3).</summary>
        public decimal Amount { get; set; }
    }
}
