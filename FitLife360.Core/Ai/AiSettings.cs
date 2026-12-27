using System;
using System.Collections.Generic;
using System.Linq;

namespace FitLife360.Core.Ai
{
    /// <summary>
    /// The "Ai." values of Web.config, none of them secret. Anything missing or wrong switches the
    /// assistant off and is listed in <see cref="Errors"/>; the rest of the site keeps working.
    /// </summary>
    public sealed class AiSettings
    {
        public bool Enabled { get; private set; }

        public string Provider { get; private set; }

        public Uri BaseUrl { get; private set; }

        public string Model { get; private set; }

        public int ContextTokens { get; private set; }

        public string KeepAlive { get; private set; }

        public int MaxAnswerTokens { get; private set; }

        /// <summary>Also the longest wait in the queue.</summary>
        public TimeSpan FirstTextTimeout { get; private set; }

        public TimeSpan TotalTimeout { get; private set; }

        public int MessagesPerHour { get; private set; }

        public int MessagesPerDay { get; private set; }

        public int MaxRunning { get; private set; }

        public int MaxWaiting { get; private set; }

        /// <summary>Whether a provider outside this computer may receive private records.</summary>
        public bool AllowPersonalDataInCloud { get; private set; }

        /// <summary>The languages that were tested and reviewed; at least one while the assistant is on.</summary>
        public IReadOnlyList<AiLanguage> Languages { get; private set; } = new AiLanguage[0];

        public IReadOnlyList<string> Errors { get; private set; }

        /// <param name="value">Returns the text of a setting, or null.</param>
        public static AiSettings Read(Func<string, string> value)
        {
            var errors = new List<string>();
            var settings = new AiSettings { Errors = errors };
            if (!Flag(value, "Ai.Enabled", errors))
            {
                return settings; // the other values do not matter while it is off
            }

            settings.Provider = Text(value, "Ai.Provider", errors);
            settings.Model = Text(value, "Ai.Ollama.Model", errors);
            settings.KeepAlive = Text(value, "Ai.Ollama.KeepAlive", errors);
            settings.ContextTokens = Number(value, "Ai.Ollama.ContextTokens", 2048, 131072, errors);
            settings.MaxAnswerTokens = Number(value, "Ai.MaxAnswerTokens", 50, 4000, errors);
            settings.FirstTextTimeout = TimeSpan.FromSeconds(Number(value, "Ai.FirstTextTimeoutSeconds", 1, 600, errors));
            settings.TotalTimeout = TimeSpan.FromSeconds(Number(value, "Ai.TotalTimeoutSeconds", 1, 900, errors));
            settings.MessagesPerHour = Number(value, "Ai.MessagesPerHour", 1, 10000, errors);
            settings.MessagesPerDay = Number(value, "Ai.MessagesPerDay", 1, 100000, errors);
            settings.MaxRunning = Number(value, "Ai.MaxRunning", 1, 100, errors);
            settings.MaxWaiting = Number(value, "Ai.MaxWaiting", 0, 1000, errors);
            settings.AllowPersonalDataInCloud = Flag(value, "Ai.AllowPersonalDataInCloud", errors);

            var codes = (Text(value, "Ai.Languages", errors) ?? string.Empty).Split(',').Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            settings.Languages = AiLanguages.All.Where(l => codes.Contains(l.Code)).ToList();
            if (codes.Count == 0 || codes.Count != settings.Languages.Count)
            {
                errors.Add("Ai.Languages needs one or more of these: " + string.Join(", ", AiLanguages.All.Select(l => l.Code)) + ".");
            }

            if (settings.Provider != null && settings.Provider != "Ollama")
            {
                errors.Add("Ai.Provider is not a known provider.");
            }

            // Ollama runs models whose name ends in "cloud" on its own servers.
            if (settings.Model != null && settings.Model.EndsWith("cloud", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add("Ai.Ollama.Model is a cloud model.");
            }

            if (settings.MaxAnswerTokens > settings.ContextTokens / 2)
            {
                errors.Add("Ai.MaxAnswerTokens must be at most half of Ai.Ollama.ContextTokens.");
            }

            if (Uri.TryCreate(value("Ai.Ollama.BaseUrl"), UriKind.Absolute, out var url)
                && url.UserInfo.Length == 0
                && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp && url.IsLoopback))
            {
                settings.BaseUrl = url;
            }
            else
            {
                errors.Add("Ai.Ollama.BaseUrl must be this computer or an https address, without a user name.");
            }

            settings.Enabled = errors.Count == 0;
            return settings;
        }

        private static string Text(Func<string, string> value, string key, ICollection<string> errors)
        {
            var text = value(key)?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                errors.Add(key + " is missing.");
                return null;
            }

            return text;
        }

        private static bool Flag(Func<string, string> value, string key, ICollection<string> errors)
        {
            var text = value(key);
            if (!bool.TryParse(text, out var flag) && !string.IsNullOrWhiteSpace(text))
            {
                errors.Add(key + " must be true or false.");
            }

            return flag;
        }

        private static int Number(Func<string, string> value, string key, int min, int max, ICollection<string> errors)
        {
            if (int.TryParse(value(key), out var number) && number >= min && number <= max)
            {
                return number;
            }

            errors.Add(key + " must be a whole number from " + min + " to " + max + ".");
            return min;
        }
    }
}
