using System;
using System.Collections.Generic;
using System.Text;
using FitLife360.Core.Ai;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Holds an answer back until each sentence is complete and has passed the checks together with all
    /// text before it. Nothing is shown from a sentence that breaks a rule.
    /// </summary>
    public sealed class AiAnswerGuard
    {
        public const string OtherLanguage = "This answer was withdrawn because it was not in a language that has been tested. Please ask in English.";

        private readonly IReadOnlyCollection<AiLanguage> _languages;
        private readonly Func<string, string> _extraCheck;
        private readonly StringBuilder _text = new StringBuilder();
        private int _released;

        /// <param name="extraCheck">Gets the text so far and returns the message to show instead, or null.</param>
        public AiAnswerGuard(IReadOnlyCollection<AiLanguage> languages, Func<string, string> extraCheck = null)
        {
            _extraCheck = extraCheck;
            _languages = languages;
        }

        /// <summary>The message to show instead of the answer; null while every check has passed.</summary>
        public string Replacement { get; private set; }

        /// <summary>The text that passed.</summary>
        public string Released => _text.ToString(0, _released);

        /// <summary>Adds text and returns what may be shown now, possibly nothing.</summary>
        public string Add(string piece)
        {
            _text.Append(piece);
            var text = _text.ToString();
            for (var end = text.Length - 1; end > _released; end--)
            {
                // A sentence ends at a new line, or at its mark followed by a space ("0.5" is not an end).
                if (text[end] == '\n' || char.IsWhiteSpace(text[end]) && ".!?।:".IndexOf(text[end - 1]) >= 0)
                {
                    return Release(end + 1);
                }
            }

            return string.Empty;
        }

        /// <summary>Checks and returns the rest when the answer has ended.</summary>
        public string Complete() => Release(_text.Length);

        private string Release(int end)
        {
            var text = _text.ToString(0, end);
            Replacement = Replacement ?? AiSafetyCheck.ForAnswer(text) ?? (AiLanguages.FindDisabled(text, _languages, out _) ? OtherLanguage : null) ?? _extraCheck?.Invoke(text);
            if (Replacement != null)
            {
                return string.Empty;
            }

            var part = text.Substring(_released);
            _released = end;
            return part;
        }
    }
}
