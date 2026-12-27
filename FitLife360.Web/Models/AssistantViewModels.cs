using System.Collections.Generic;
using FitLife360.Core.Ai;

namespace FitLife360.Web.Models
{
    public class AssistantViewModel
    {
        public bool Enabled { get; set; }

        /// <summary>One of AiTopics.</summary>
        public string Topic { get; set; } = AiTopics.General;

        public bool IsFood => Topic == AiTopics.Food;

        /// <summary>Empty for a new chat.</summary>
        public string ConversationId { get; set; }

        public bool UseMyRecords { get; set; }

        public IReadOnlyList<AiChatMessage> Messages { get; set; } = new AiChatMessage[0];
    }
}
