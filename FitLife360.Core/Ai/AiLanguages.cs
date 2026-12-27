using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace FitLife360.Core.Ai
{
    /// <summary>One language the assistant knows about, whether it is switched on or not.</summary>
    public sealed class AiLanguage
    {
        internal AiLanguage(string code, string englishName, string notReady, char first, char last, string latinWords)
        {
            Code = code;
            EnglishName = englishName;
            NotReady = notReady;
            FirstLetter = first;
            LastLetter = last;
            LatinWords = latinWords == null ? null : new Regex(@"\b(" + latinWords + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>As used in the setting Ai.Languages.</summary>
        public string Code { get; }

        public string EnglishName { get; }

        /// <summary>"Answers in this language are not ready", in the language itself. No health advice in it.</summary>
        public string NotReady { get; }

        internal char FirstLetter { get; }

        internal char LastLetter { get; }

        /// <summary>Common small words when the language is typed in English letters; no food names.</summary>
        internal Regex LatinWords { get; }

        internal bool IsUsedIn(string text)
        {
            return text.Any(c => c >= FirstLetter && c <= LastLetter && char.IsLetter(c))
                || LatinWords != null && LatinWords.Matches(text).Cast<Match>().Select(m => m.Value.ToLowerInvariant()).Distinct().Skip(1).Any();
        }
    }

    /// <summary>
    /// The languages of the assistant. Ai.Languages in Web.config switches each one on. Before adding a
    /// code there, follow the checklist in docs/ai/language-support.md.
    /// </summary>
    public static class AiLanguages
    {
        public static readonly AiLanguage English = new AiLanguage("en", "English", null, 'A', 'z', null);

        public static readonly AiLanguage Hindi = new AiLanguage("hi", "Hindi", "हिंदी में जवाब अभी तैयार नहीं हैं।", '\u0900', '\u097F',
            "kaise|kya|kyun|kyon|hai|hain|mera|meri|mujhe|mai|kare|karen|karna|karoon|karu|chahiye|nahi|nahin|kitna|kitni|liye|aur|wajan|vajan|wazan|ghatana|ghataye|ghataen|khana|khaye|khau|raat");

        public static readonly AiLanguage Telugu = new AiLanguage("te", "Telugu", "తెలుగులో సమాధానాలు ఇంకా సిద్ధంగా లేవు.", '\u0C00', '\u0C7F',
            "ela|enti|emiti|baruvu|bharuvu|taggali|thaggali|taggadam|thaggadam|taggadaniki|cheyali|cheyyali|cheyadam|nenu|naaku|naku|naa|tinali|thinali|undi|enduku|kavali|roju|vyayamam|eppudu");

        public static readonly IReadOnlyList<AiLanguage> All = new[] { English, Hindi, Telugu };

        /// <summary>
        /// The first language in the text that is not switched on. <paramref name="language"/> is null for
        /// a writing system the assistant does not know. Returns false when all of the text is allowed.
        /// </summary>
        public static bool FindDisabled(string text, IReadOnlyCollection<AiLanguage> enabled, out AiLanguage language)
        {
            language = All.FirstOrDefault(l => l != English && !enabled.Contains(l) && l.IsUsedIn(text));
            return language != null || text.Any(c => IsForeign(c) && !All.Any(l => c >= l.FirstLetter && c <= l.LastLetter));
        }

        /// <summary>A letter outside Latin, Greek (used for vitamins and units) and letter-like symbols.</summary>
        private static bool IsForeign(char c)
        {
            return c > '\u024F' && char.IsLetter(c) && !(c >= '\u0370' && c <= '\u03FF') && !(c >= '\u1E00' && c <= '\u214F');
        }
    }
}
