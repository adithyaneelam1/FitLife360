using System.Text;
using FitLife360.Services.Common;

namespace FitLife360.Services.Foods
{
    public static class SlugGenerator
    {
        public const int MaxLength = 160;

        /// <summary>URL-safe ASCII slug ("Dry Fruits & Nuts" → "dry-fruits-nuts"); "food" if nothing usable remains.</summary>
        public static string Generate(string text)
        {
            var folded = TextNormalizer.FoldForSearch(text) ?? string.Empty;
            var builder = new StringBuilder(folded.Length);
            var lastWasDash = true;

            foreach (var ch in folded)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                {
                    builder.Append(ch);
                    lastWasDash = false;
                }
                else if (!lastWasDash)
                {
                    builder.Append('-');
                    lastWasDash = true;
                }
            }

            var slug = builder.ToString().Trim('-');
            if (slug.Length > MaxLength)
            {
                slug = slug.Substring(0, MaxLength).Trim('-');
            }

            return slug.Length == 0 ? "food" : slug;
        }

        /// <summary>Appends "-2", "-3", … to make a slug unique.</summary>
        public static string WithSuffix(string slug, int number)
        {
            var suffix = "-" + number;
            var stem = slug.Length + suffix.Length > MaxLength ? slug.Substring(0, MaxLength - suffix.Length).Trim('-') : slug;
            return stem + suffix;
        }
    }
}
