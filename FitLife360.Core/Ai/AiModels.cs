using System;
using System.Collections.Generic;
using FitLife360.Core.Foods;

namespace FitLife360.Core.Ai
{
    public enum AiRole
    {
        System = 0,
        User = 1,
        Assistant = 2
    }

    public enum AiErrorKind
    {
        None = 0,
        Disabled = 1,

        /// <summary>The provider does not answer at all.</summary>
        Unavailable = 2,
        ModelMissing = 3,

        /// <summary>Too many questions at the same time.</summary>
        Busy = 4,
        Timeout = 5,

        /// <summary>The person asked too many questions.</summary>
        LimitReached = 6,
        InvalidInput = 7,
        BadResponse = 8,

        /// <summary>Stop was pressed or the page was closed.</summary>
        Cancelled = 9
    }

    public sealed class AiMessage
    {
        public AiMessage(AiRole role, string content)
        {
            Role = role;
            Content = content;
        }

        public AiRole Role { get; }

        public string Content { get; }
    }

    /// <summary>What every provider receives. It has no user id, name or email address.</summary>
    public sealed class AiRequest
    {
        public IReadOnlyList<AiMessage> Messages { get; set; }

        /// <summary>The conversation holds values from the person's private records.</summary>
        public bool ContainsPersonalData { get; set; }
    }

    public sealed class AiResponse
    {
        /// <summary>The whole answer, or what arrived before the error.</summary>
        public string Text { get; set; } = string.Empty;

        public AiErrorKind Error { get; set; }

        /// <summary>The answer reached the length limit.</summary>
        public bool WasCutOff { get; set; }

        public int PromptTokens { get; set; }

        public int AnswerTokens { get; set; }
    }

    /// <summary>What a topic adds to one question.</summary>
    public sealed class AiContext
    {
        public static readonly AiContext None = new AiContext();

        public string Text { get; set; }

        /// <summary>Shown under the answer, so the person knows what was used.</summary>
        public string UsedLabel { get; set; }

        public bool IsPersonal { get; set; }

        /// <summary>Facts from the Food encyclopedia, shown above the answer and apart from it.</summary>
        public FoodAnswer Food { get; set; }

        /// <summary>Shown instead of asking the model; empty when Food already says everything, null to ask the model.</summary>
        public string Notice { get; set; }

        /// <summary>An extra check for the answer: the message to show instead of it, or null.</summary>
        public Func<string, string> CheckAnswer { get; set; }

        /// <summary>The model gets only this question, so nothing from an earlier answer comes back as a fact.</summary>
        public bool WithoutHistory { get; set; }
    }

    /// <summary>The topics; each has its own page and its own conversation.</summary>
    public static class AiTopics
    {
        public const string General = "general";
        public const string Food = "food";

        public static readonly IReadOnlyList<string> All = new[] { General, Food };
    }

    public sealed class AiQuestion
    {
        public string ConversationId { get; set; }

        public string Text { get; set; }

        public bool UseMyRecords { get; set; }

        /// <summary>Set by the chat service: the foods of the previous answer, for a question about "it".</summary>
        public IReadOnlyList<string> EarlierFoods { get; set; } = new string[0];
    }

    public sealed class AiChatResult
    {
        public AiErrorKind Error { get; set; }

        /// <summary>For the person; null when all went well.</summary>
        public string ErrorMessage { get; set; }

        public string ConversationId { get; set; }

        /// <summary>The earlier messages were already gone, so this answer did not know them.</summary>
        public bool Restarted { get; set; }

        public string UsedLabel { get; set; }

        public bool WasCutOff { get; set; }

        /// <summary>A fixed message of the site, shown instead of an AI answer; null for an AI answer. Empty when the food facts say everything.</summary>
        public string Notice { get; set; }
    }

    /// <summary>A finished message as shown on the page.</summary>
    public sealed class AiChatMessage
    {
        public bool IsQuestion { get; set; }

        /// <summary>A fixed message of the site, not written by AI.</summary>
        public bool IsNotice { get; set; }

        public FoodAnswer Food { get; set; }

        public string Text { get; set; }

        public string UsedLabel { get; set; }

        public bool WasCutOff { get; set; }
    }
}
