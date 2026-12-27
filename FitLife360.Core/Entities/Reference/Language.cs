namespace FitLife360.Core.Entities.Reference
{
    /// <summary>Language for food names, translations and notes (en, te, hi, …). New languages are rows, not schema changes.</summary>
    public class Language : BaseEntity
    {
        public const string EnglishCode = "en";
        public const string TeluguCode = "te";
        public const string HindiCode = "hi";

        /// <summary>ISO 639-1 code where one exists.</summary>
        public string Code { get; set; }

        /// <summary>English name, e.g. "Telugu".</summary>
        public string Name { get; set; }

        /// <summary>Name in its own script, e.g. "తెలుగు".</summary>
        public string NativeName { get; set; }

        public bool IsActive { get; set; } = true;

        public int SortOrder { get; set; }
    }
}
