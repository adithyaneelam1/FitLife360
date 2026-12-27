using FitLife360.Core.Entities.Reference;

namespace FitLife360.Core.Entities.Foods
{
    /// <summary>A name of a food in one language (English, Telugu, Hindi or any other). Searchable.</summary>
    public class FoodName : BaseEntity
    {
        public int FoodId { get; set; }

        public virtual Food Food { get; set; }

        public int LanguageId { get; set; }

        public virtual Language Language { get; set; }

        /// <summary>Name in the language's own script, e.g. "అరటిపండు", "केला".</summary>
        public string Name { get; set; }

        /// <summary>Latin-script spelling for search, e.g. "aratipandu", "kela".</summary>
        public string Transliteration { get; set; }

        /// <summary>The preferred name for this language.</summary>
        public bool IsPrimary { get; set; }

        /// <summary>Optimistic concurrency token for edits of this row (not the food's token).</summary>
        public byte[] RowVersion { get; set; }
    }
}
