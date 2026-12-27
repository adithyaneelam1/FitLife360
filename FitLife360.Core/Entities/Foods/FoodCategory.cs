using System.Collections.Generic;

namespace FitLife360.Core.Entities.Foods
{
    public class FoodCategory : BaseEntity
    {
        public string Name { get; set; }

        public string Slug { get; set; }

        /// <summary>Sub-folder of Uploads/foods for this category's images, e.g. "fruits", "meat-seafood".</summary>
        public string ImageFolder { get; set; }

        public string Description { get; set; }

        public int SortOrder { get; set; }

        public bool IsActive { get; set; } = true;

        public virtual ICollection<FoodCategoryTranslation> Translations { get; set; } = new List<FoodCategoryTranslation>();

        public virtual ICollection<Food> Foods { get; set; } = new List<Food>();
    }
}
