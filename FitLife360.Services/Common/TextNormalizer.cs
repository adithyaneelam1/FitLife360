using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FitLife360.Services.Common
{
    public static class TextNormalizer
    {
        private static readonly Regex Whitespace = new Regex(@"\s+", RegexOptions.Compiled);

        /// <summary>Trims and collapses internal whitespace; returns null for empty input.</summary>
        public static string Clean(string value)
        {
            if (value == null)
            {
                return null;
            }

            var cleaned = Whitespace.Replace(value, " ").Trim();
            return cleaned.Length == 0 ? null : cleaned;
        }

        /// <summary>
        /// Latin-script search key: lower case, diacritics removed ("Kelā" → "kela").
        /// Telugu/Devanagari text is left as is (only cleaned).
        /// </summary>
        public static string FoldForSearch(string value)
        {
            var cleaned = Clean(value);
            if (cleaned == null)
            {
                return null;
            }

            var decomposed = cleaned.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var ch in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(ch);

                // Strip combining marks only from Latin letters; Indic scripts need their vowel signs.
                if (category == UnicodeCategory.NonSpacingMark && builder.Length > 0 && builder[builder.Length - 1] < 0x0250)
                {
                    continue;
                }

                builder.Append(ch);
            }

            return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        }

        public static string Truncate(string value, int maxLength)
        {
            return value == null || value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }
    }
}
