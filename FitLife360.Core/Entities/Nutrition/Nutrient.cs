using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Nutrition
{
    /// <summary>Definition of a nutrient and its unit (lookup data). Holds no food values.</summary>
    public class Nutrient : BaseEntity
    {
        /// <summary>Stable code, e.g. "PROTEIN", "VIT_C".</summary>
        public string Code { get; set; }

        public string Name { get; set; }

        /// <summary>kcal, g, mg or µg — always per 100 g edible portion.</summary>
        public string Unit { get; set; }

        public NutrientGroup Group { get; set; }

        public int SortOrder { get; set; }

        /// <summary>Shown as a headline figure (energy and macronutrients).</summary>
        public bool IsCore { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
