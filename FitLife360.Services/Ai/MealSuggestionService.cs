using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Diet;
using FitLife360.Core.Enums;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Services.Diet;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Asks the model which foods go together in one meal. It chooses numbers from a list of foods that
    /// already fit the person, and nothing it writes is shown: a reply that is not a short list of those
    /// numbers is refused. Amounts and nutrition are worked out by the planner.
    /// </summary>
    public class MealSuggestionService
    {
        public const string TooFewFoods = "There are too few other foods for this meal that fit your choices.";

        private const string LogTopic = "meal";
        private const int MaxFoods = 40;
        private const int MinChosen = 2;
        private const int MaxChosen = 4;

        private const string Instructions =
            "You choose foods for one meal of a person in India. You get a numbered list of foods.\n" +
            "Choose 2 to 4 foods from the list that are commonly eaten together in this meal.\n" +
            "Reply only with their numbers, separated by commas, for example: 3, 7, 12\n" +
            "Write no words, no amounts and no explanation.";

        private static readonly Regex Reply = new Regex(@"^\s*\[?\s*(\d{1,3})(?:\s*,\s*(\d{1,3}))*\s*\]?\s*\.?\s*$", RegexOptions.CultureInvariant);

        private readonly AiSettings _settings;
        private readonly IAiProvider _provider;
        private readonly AiRequestLimiter _limiter;

        public MealSuggestionService(AiSettings settings, IAiProvider provider, AiRequestLimiter limiter)
        {
            _settings = settings;
            _provider = provider;
            _limiter = limiter;
        }

        public async Task<MealSuggestion> SuggestAsync(IReadOnlyList<PlannerFood> candidates, MealType meal, Actor actor, CancellationToken cancel)
        {
            if (actor == null)
            {
                throw new ArgumentNullException(nameof(actor));
            }

            if (!_settings.Enabled)
            {
                return Failed(AiErrorKind.Disabled);
            }

            if (!_provider.IsLocal && !_settings.AllowPersonalDataInCloud)
            {
                return new MealSuggestion { Error = AiErrorKind.InvalidInput, ErrorMessage = "Your choices cannot be used with this assistant." };
            }

            if (candidates.Count < MinChosen)
            {
                return new MealSuggestion { Error = AiErrorKind.InvalidInput, ErrorMessage = TooFewFoods };
            }

            var random = new Random();
            var foods = candidates.OrderBy(f => random.Next()).Take(MaxFoods).ToList();
            using (var ticket = await _limiter.EnterAsync(actor.UserId, cancel))
            {
                if (ticket.Error != AiErrorKind.None)
                {
                    AiChatService.Write(LogTopic, _settings.Model, ticket.Error, new AiResponse(), TimeSpan.Zero, false);
                    return Failed(ticket.Error, ticket.RetryAtUtc);
                }

                var clock = Stopwatch.StartNew();
                AiResponse response;
                try
                {
                    // The list was made with the person's diet and allergies, so it counts as personal.
                    response = await _provider.ChatAsync(new AiRequest { Messages = BuildMessages(foods, meal), ContainsPersonalData = true }, text => Task.CompletedTask, cancel);
                }
                catch
                {
                    ticket.Refund();
                    throw;
                }

                var chosen = response.Error == AiErrorKind.None ? Read(response.Text, foods) : null;
                var error = response.Error == AiErrorKind.None && chosen == null ? AiErrorKind.BadResponse : response.Error;
                AiChatService.Write(LogTopic, _settings.Model, error, response, clock.Elapsed, false);
                if (error != AiErrorKind.None)
                {
                    ticket.Refund();
                    return Failed(error);
                }

                return new MealSuggestion { Foods = chosen };
            }
        }

        private static IReadOnlyList<AiMessage> BuildMessages(IReadOnlyList<PlannerFood> foods, MealType meal)
        {
            var lines = foods.Select((f, i) => (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + f.Name + " (" + f.CategoryName + ")");
            return new[]
            {
                new AiMessage(AiRole.System, Instructions),
                new AiMessage(AiRole.User, "Meal: " + DietRules.NameOf(meal).ToLowerInvariant() + "\nFoods:\n" + string.Join("\n", lines))
            };
        }

        /// <summary>Null unless the whole reply is 2 to 4 different numbers of the list.</summary>
        public static IReadOnlyList<PlannerFood> Read(string reply, IReadOnlyList<PlannerFood> foods)
        {
            var match = Reply.Match(reply ?? string.Empty);
            if (!match.Success)
            {
                return null;
            }

            var numbers = match.Groups[1].Captures.Cast<Capture>().Concat(match.Groups[2].Captures.Cast<Capture>()).Select(c => int.Parse(c.Value, CultureInfo.InvariantCulture)).Distinct().ToList();
            return numbers.Count < MinChosen || numbers.Count > MaxChosen || numbers.Any(n => n < 1 || n > foods.Count) ? null : numbers.Select(n => foods[n - 1]).ToList();
        }

        private static MealSuggestion Failed(AiErrorKind error, DateTime? retryAtUtc = null)
        {
            var message = error == AiErrorKind.BadResponse ? "The AI gave no usable suggestion. Try again, or use one of the other meals." : error == AiErrorKind.Timeout ? "This took too long. Try again later." : AiChatService.MessageFor(error, retryAtUtc);
            return new MealSuggestion { Error = error, ErrorMessage = message };
        }
    }

    public sealed class MealSuggestion
    {
        public IReadOnlyList<PlannerFood> Foods { get; set; }

        public AiErrorKind Error { get; set; }

        /// <summary>For the person; null when all went well.</summary>
        public string ErrorMessage { get; set; }
    }
}
