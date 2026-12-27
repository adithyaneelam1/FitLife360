using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;

namespace FitLife360.Services.Ai
{
    /// <summary>Answers one question: checks, limits, conversation, context, provider, result.</summary>
    public class AiChatService
    {
        public const int MaxQuestionLength = 1000;

        private const int MaxHistoryMessages = 8;

        private const string NoExplanation = "There is no AI explanation this time. ";

        /// <summary>Time, topic, duration, token counts and error kind. Never questions, answers, records or user ids.</summary>
        public static readonly TraceSource Log = new TraceSource("FitLife360.Ai", SourceLevels.Information);

        private readonly AiSettings _settings;
        private readonly IAiProvider _provider;
        private readonly AiConversationStore _conversations;
        private readonly AiRequestLimiter _limiter;
        private readonly IAiModule _module;

        public AiChatService(AiSettings settings, IAiProvider provider, AiConversationStore conversations, AiRequestLimiter limiter, IAiModule module)
        {
            _settings = settings;
            _provider = provider;
            _conversations = conversations;
            _limiter = limiter;
            _module = module;
        }

        /// <param name="onText">Receives each piece of the answer. Not called when the result is an error before any text.</param>
        /// <param name="onFood">Receives the facts from the Food encyclopedia, if any, before the text.</param>
        public async Task<AiChatResult> AskAsync(AiQuestion question, Actor actor, Func<string, Task> onText, CancellationToken cancel, Func<FoodAnswer, Task> onFood = null)
        {
            if (actor == null)
            {
                throw new ArgumentNullException(nameof(actor));
            }

            if (!_settings.Enabled)
            {
                return Failed(AiErrorKind.Disabled);
            }

            question.Text = question.Text?.Trim().Replace("\r\n", "\n");
            if (string.IsNullOrEmpty(question.Text) || question.Text.Length > MaxQuestionLength)
            {
                return Failed(AiErrorKind.InvalidInput);
            }

            // Before the limits: someone in trouble always gets this message.
            var emergency = AiEmergencyCheck.MessageFor(question.Text);
            if (emergency != null)
            {
                return Notice(question, actor, emergency);
            }

            if (AiLanguages.FindDisabled(question.Text, _settings.Languages, out var language))
            {
                return new AiChatResult { Error = AiErrorKind.InvalidInput, ErrorMessage = NotReady(language) };
            }

            var unsafeQuestion = AiSafetyCheck.ForQuestion(question.Text);
            if (unsafeQuestion != null)
            {
                return Notice(question, actor, unsafeQuestion);
            }

            // Before the queue: facts that need no AI do not wait for it and do not count as a question.
            var earlier = _conversations.Find(actor.UserId, _module.Key);
            question.EarlierFoods = (earlier?.Id == question.ConversationId ? earlier?.Messages.LastOrDefault(m => m.Food != null)?.Food.Slugs : null) ?? new string[0];
            var context = await _module.GetContextAsync(question, actor);
            if (context.Notice != null)
            {
                await ShowFoodAsync(context, onFood);
                return Finish(Conversation(question, actor, out var isNew), isNew, question, context.Notice, context, false, true);
            }

            using (var ticket = await _limiter.EnterAsync(actor.UserId, cancel))
            {
                if (ticket.Error != AiErrorKind.None)
                {
                    Write(ticket.Error, new AiResponse(), TimeSpan.Zero);
                    return await WithoutAnswerAsync(ticket.Error, ticket.RetryAtUtc, question, actor, context, onFood);
                }

                AiResponse response;
                AiConversation conversation;
                bool restarted;
                var guard = new AiAnswerGuard(_settings.Languages, context.CheckAnswer);
                var clock = Stopwatch.StartNew();
                try
                {
                    conversation = Conversation(question, actor, out restarted);
                    var isPersonal = context.IsPersonal || conversation.HasPersonalData;
                    if (isPersonal && !_provider.IsLocal && !_settings.AllowPersonalDataInCloud)
                    {
                        ticket.Refund();
                        return new AiChatResult { Error = AiErrorKind.InvalidInput, ErrorMessage = "Your records cannot be used with this assistant. Clear the chat, switch your records off and ask again." };
                    }

                    await ShowFoodAsync(context, onFood);
                    var request = new AiRequest { Messages = BuildMessages(conversation, question.Text, context), ContainsPersonalData = isPersonal };
                    response = await AskGuardedAsync(request, guard, onText, cancel);
                }
                catch
                {
                    ticket.Refund();
                    throw;
                }

                Write(response.Error, response, clock.Elapsed, guard.Replacement != null);
                if (guard.Replacement != null)
                {
                    return Finish(conversation, restarted, question, guard.Replacement, context, false, true);
                }

                if (response.Error == AiErrorKind.None || response.Error == AiErrorKind.Cancelled && (guard.Released.Length > 0 || context.Food != null))
                {
                    var result = Finish(conversation, restarted, question, guard.Released, context, response.WasCutOff || response.Error == AiErrorKind.Cancelled);
                    result.Error = response.Error;
                    return result;
                }

                if (response.Error == AiErrorKind.Cancelled)
                {
                    return Failed(response.Error);
                }

                ticket.Refund();
                return context.Food == null ? Failed(response.Error) : Finish(conversation, restarted, question, NoExplanation + MessageFor(response.Error, null), context, false, true);
            }
        }

        private static Task ShowFoodAsync(AiContext context, Func<FoodAnswer, Task> onFood) => context.Food == null || onFood == null ? Task.CompletedTask : onFood(context.Food);

        /// <summary>Facts from the Food encyclopedia are shown also when the model may not be asked now.</summary>
        private async Task<AiChatResult> WithoutAnswerAsync(AiErrorKind error, DateTime? retryAtUtc, AiQuestion question, Actor actor, AiContext context, Func<FoodAnswer, Task> onFood)
        {
            if (context.Food == null || error == AiErrorKind.Cancelled)
            {
                return Failed(error, retryAtUtc);
            }

            await ShowFoodAsync(context, onFood);
            return Finish(Conversation(question, actor, out var restarted), restarted, question, NoExplanation + MessageFor(error, retryAtUtc), context, false, true);
        }

        /// <summary>Passes on only checked text, and stops the model as soon as a check fails.</summary>
        private async Task<AiResponse> AskGuardedAsync(AiRequest request, AiAnswerGuard guard, Func<string, Task> onText, CancellationToken cancel)
        {
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                async Task ShowAsync(string text)
                {
                    if (guard.Replacement != null)
                    {
                        stop.Cancel();
                    }
                    else if (text.Length > 0)
                    {
                        await onText(text);
                    }
                }

                var response = await _provider.ChatAsync(request, piece => ShowAsync(guard.Add(piece)), stop.Token);
                if (response.Error == AiErrorKind.None && guard.Replacement == null)
                {
                    await ShowAsync(guard.Complete());
                }

                return response;
            }
        }

        /// <summary>The instructions, as much recent history as fits, then the records and the question.</summary>
        internal IReadOnlyList<AiMessage> BuildMessages(AiConversation conversation, string question, AiContext context)
        {
            var instructions = _module.InstructionsFor(string.Join(" or ", _settings.Languages.Select(l => l.EnglishName)));
            var last = context.Text == null ? question : context.Text + "\n\nQuestion: " + question;
            var room = _settings.ContextTokens - _settings.MaxAnswerTokens - 100 - Tokens(instructions) - Tokens(last);
            var history = new List<AiMessage>();
            var earlier = context.WithoutHistory ? new AiChatMessage[0] : conversation.Messages;

            // Whole question-and-answer pairs, newest first. Questions that got a fixed message are left out.
            for (var i = earlier.Count - 2; i >= 0 && history.Count < MaxHistoryMessages; i -= 2)
            {
                if (earlier[i + 1].IsNotice)
                {
                    continue;
                }

                room -= Tokens(earlier[i].Text) + Tokens(earlier[i + 1].Text);
                if (room < 0)
                {
                    break;
                }

                history.Insert(0, new AiMessage(AiRole.Assistant, earlier[i + 1].Text));
                history.Insert(0, new AiMessage(AiRole.User, earlier[i].Text));
            }

            return new[] { new AiMessage(AiRole.System, instructions) }.Concat(history).Concat(new[] { new AiMessage(AiRole.User, last) }).ToList();
        }

        /// <summary>A careful guess. Measured with qwen3.5: about 0.2 tokens for an English letter, 0.4 for Hindi and 0.55 for Telugu.</summary>
        private static int Tokens(string text) => text.Sum(c => c < 128 ? 1 : 2) / 3 + 8;

        /// <summary>
        /// The conversation the page shows, or a new one. It is fixed before the answer starts, so a chat
        /// that is cleared meanwhile (also by logging out) does not come back with the answer.
        /// </summary>
        private AiConversation Conversation(AiQuestion question, Actor actor, out bool restarted)
        {
            var conversation = _conversations.Find(actor.UserId, _module.Key);
            var isCurrent = conversation != null && conversation.Id == question.ConversationId;
            restarted = !isCurrent && !string.IsNullOrEmpty(question.ConversationId);
            return isCurrent ? conversation : _conversations.Start(actor.UserId, _module.Key);
        }

        private static AiChatResult Finish(AiConversation conversation, bool restarted, AiQuestion question, string answer, AiContext context, bool cutOff, bool isNotice = false)
        {
            conversation.UseMyRecords = question.UseMyRecords;
            conversation.HasPersonalData |= context.IsPersonal;
            conversation.Add(question.Text, new AiChatMessage { Text = answer, UsedLabel = isNotice ? null : context.UsedLabel, WasCutOff = cutOff, IsNotice = isNotice, Food = context.Food });
            return new AiChatResult { ConversationId = conversation.Id, Restarted = restarted, UsedLabel = isNotice ? null : context.UsedLabel, WasCutOff = cutOff, Notice = isNotice ? answer : null };
        }

        /// <summary>A fixed message without asking the model.</summary>
        private AiChatResult Notice(AiQuestion question, Actor actor, string text) => Finish(Conversation(question, actor, out var restarted), restarted, question, text, AiContext.None, false, true);

        private string NotReady(AiLanguage language)
        {
            var enabled = string.Join(" or ", _settings.Languages.Select(l => l.EnglishName));
            return ((language?.NotReady ?? string.Empty) + " Answers in " + (language?.EnglishName ?? "this language") + " are not ready yet. Please ask in " + enabled + ".").Trim();
        }

        private static AiChatResult Failed(AiErrorKind error, DateTime? retryAtUtc = null) => new AiChatResult { Error = error, ErrorMessage = MessageFor(error, retryAtUtc) };

        internal static string MessageFor(AiErrorKind error, DateTime? retryAtUtc)
        {
            switch (error)
            {
                case AiErrorKind.Disabled:
                    return "The assistant is switched off.";
                case AiErrorKind.InvalidInput:
                    return "Type a question of up to " + MaxQuestionLength.ToString("N0", CultureInfo.InvariantCulture) + " characters.";
                case AiErrorKind.Busy:
                    return "The assistant is busy. Try again in a minute.";
                case AiErrorKind.Timeout:
                    return "This took too long. Try a shorter question.";
                case AiErrorKind.LimitReached:
                    // India time, like the rest of the site; rounded up to the next minute.
                    var at = retryAtUtc.GetValueOrDefault().AddMinutes(331);
                    return "You have reached the limit. Try again at " + at.ToString("HH:mm 'on' d MMM", CultureInfo.InvariantCulture) + ".";
                case AiErrorKind.BadResponse:
                    return "The assistant could not finish the answer. Try again.";
                case AiErrorKind.Cancelled:
                    return "Stopped.";
                default:
                    return "The assistant is not available right now.";
            }
        }

        private void Write(AiErrorKind error, AiResponse response, TimeSpan duration, bool withdrawn = false) => Write(_module.Key, _settings.Model, error, response, duration, withdrawn);

        internal static void Write(string topic, string model, AiErrorKind error, AiResponse response, TimeSpan duration, bool withdrawn)
        {
            var isFault = error == AiErrorKind.Unavailable || error == AiErrorKind.ModelMissing || error == AiErrorKind.BadResponse || error == AiErrorKind.Timeout;
            Log.TraceEvent(isFault ? TraceEventType.Warning : TraceEventType.Information, (int)error, string.Format(CultureInfo.InvariantCulture,
                "topic={0} result={1} seconds={2:0.0} promptTokens={3} answerTokens={4}{5}{6}",
                topic, error, duration.TotalSeconds, response.PromptTokens, response.AnswerTokens,
                error == AiErrorKind.ModelMissing ? " model=" + model : string.Empty,
                withdrawn ? " withdrawn" : string.Empty));
        }
    }
}
