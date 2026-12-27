using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Caching;
using FitLife360.Core.Ai;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Conversations in server memory only: one for each person and topic, gone after the idle time, after
    /// logging out or when the site restarts. A conversation is found by its owner's id, so another
    /// person's conversation id finds nothing.
    /// </summary>
    public sealed class AiConversationStore : IDisposable
    {
        private readonly MemoryCache _cache = new MemoryCache("FitLife360.Ai");
        private readonly TimeSpan _idle;

        public AiConversationStore(TimeSpan idle)
        {
            _idle = idle;
        }

        /// <summary>The person's conversation, or null.</summary>
        public AiConversation Find(string userId, string topic = AiTopics.General) => (AiConversation)_cache.Get(Key(userId, topic));

        /// <summary>Replaces the person's earlier conversation about this topic, if any.</summary>
        public AiConversation Start(string userId, string topic = AiTopics.General)
        {
            var conversation = new AiConversation();
            _cache.Set(Key(userId, topic), conversation, new CacheItemPolicy { SlidingExpiration = _idle });
            return conversation;
        }

        public void Clear(string userId, string topic = AiTopics.General) => _cache.Remove(Key(userId, topic));

        /// <summary>Every topic, for logging out.</summary>
        public void ClearAll(string userId)
        {
            foreach (var topic in AiTopics.All)
            {
                Clear(userId, topic);
            }
        }

        private static string Key(string userId, string topic) => topic + "|" + userId;

        public void Dispose() => _cache.Dispose();
    }

    public sealed class AiConversation
    {
        private const int MaxMessages = 40;

        private readonly List<AiChatMessage> _messages = new List<AiChatMessage>();

        public string Id { get; } = Guid.NewGuid().ToString("N");

        /// <summary>The state of the "Use my tracking records" switch.</summary>
        public bool UseMyRecords { get; set; }

        /// <summary>Stays true once private values were used, because later questions include earlier answers.</summary>
        public bool HasPersonalData { get; set; }

        /// <summary>A copy, oldest first.</summary>
        public IReadOnlyList<AiChatMessage> Messages
        {
            get
            {
                lock (_messages)
                {
                    return _messages.ToList();
                }
            }
        }

        public void Add(string question, AiChatMessage answer)
        {
            lock (_messages)
            {
                _messages.Add(new AiChatMessage { IsQuestion = true, Text = question });
                _messages.Add(answer);
                if (_messages.Count > MaxMessages)
                {
                    _messages.RemoveRange(0, 2);
                }
            }
        }
    }
}
