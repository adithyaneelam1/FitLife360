namespace FitLife360.Core.Entities.Foods
{
    public class FoodVariety : BaseEntity
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public int SortOrder { get; set; }

        /// <summary>Optimistic concurrency token for edits of this row (not the food's token).</summary>
        public byte[] RowVersion { get; set; }
    }
}
