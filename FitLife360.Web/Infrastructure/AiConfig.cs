using System;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using FitLife360.Core.Ai;
using FitLife360.Core.Interfaces;
using FitLife360.Data;
using FitLife360.Services.Ai;
using FitLife360.Services.Foods;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>The assistant's settings and the parts that live as long as the site.</summary>
    public static class AiConfig
    {
        public static readonly AiSettings Settings = AiSettings.Read(key => ConfigurationManager.AppSettings[key]);

        public static readonly AiConversationStore Conversations = new AiConversationStore(TimeSpan.FromMinutes(30));

        private static readonly IAiProvider Provider = Settings.Enabled ? AiProviderFactory.Create(Settings) : null;

        private static readonly AiRequestLimiter Limiter = Settings.Enabled ? new AiRequestLimiter(Settings) : null;

        /// <summary>Sends the assistant's log to a file, starting with any wrong settings.</summary>
        public static void StartLog(string path)
        {
            AiChatService.Log.Listeners.Clear();
            AiChatService.Log.Listeners.Add(new FileListener(path));
            foreach (var error in Settings.Errors)
            {
                AiChatService.Log.TraceEvent(TraceEventType.Error, 0, "The assistant is switched off: " + error);
            }
        }

        /// <summary>All topics share the connection to the model, the limits and the store.</summary>
        public static AiChatService CreateChat(FitLife360DbContext db, string topic)
        {
            var records = new TrackingContextBuilder(db);
            var module = topic == AiTopics.Food
                ? new FoodModule(new FoodSearchService(db), new FoodComparisonService(db), records.BuildAsync)
                : (IAiModule)new GeneralModule(records);
            return new AiChatService(Settings, Provider, Conversations, Limiter, module);
        }

        /// <summary>Shares the connection to the model and the limits with the assistant.</summary>
        public static MealSuggestionService CreateMealSuggestions() => new MealSuggestionService(Settings, Provider, Limiter);

        /// <summary>One line for each event. The file is not kept open, so a restarting site can still write to it.</summary>
        private sealed class FileListener : TraceListener
        {
            private readonly string _path;

            public FileListener(string path)
            {
                _path = path;
            }

            public override bool IsThreadSafe => false; // .NET then calls it one event at a time

            public override void TraceEvent(TraceEventCache eventCache, string source, TraceEventType eventType, int id, string message)
            {
                WriteLine(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "Z " + eventType + " " + message);
            }

            public override void Write(string message)
            {
                try
                {
                    File.AppendAllText(_path, message);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // A log that cannot be written must not break the page.
                }
            }

            public override void WriteLine(string message) => Write(message + Environment.NewLine);
        }
    }
}
