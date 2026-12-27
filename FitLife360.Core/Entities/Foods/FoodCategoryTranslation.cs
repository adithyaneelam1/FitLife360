using FitLife360.Core.Entities.Reference;

namespace FitLife360.Core.Entities.Foods
{
    public class FoodCategoryTranslation : BaseEntity
    {
        public int FoodCategoryId { get; set; }

        public virtual FoodCategory FoodCategory { get; set; }

        public int LanguageId { get; set; }

        public virtual Language Language { get; set; }

        public string Name { get; set; }
    }
}
