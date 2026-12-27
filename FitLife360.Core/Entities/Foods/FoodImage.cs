namespace FitLife360.Core.Entities.Foods
{
    public class FoodImage : BaseEntity
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        /// <summary>Site-relative path, e.g. "Uploads/foods/fruits/3f9c…e1.jpg" (random file name).</summary>
        public string FilePath { get; set; }

        public string ContentType { get; set; }

        public int FileSizeBytes { get; set; }

        public string AltText { get; set; }

        /// <summary>Photographer / owner credit (required before publishing).</summary>
        public string Credit { get; set; }

        /// <summary>Licence, e.g. "CC BY 4.0" or "Owned by FitLife360".</summary>
        public string License { get; set; }

        public string SourceUrl { get; set; }

        public bool IsPrimary { get; set; }

        public int SortOrder { get; set; }

        /// <summary>Optimistic concurrency token for edits of this row (not the food's token).</summary>
        public byte[] RowVersion { get; set; }
    }
}
