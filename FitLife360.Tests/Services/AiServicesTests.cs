using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Services.Ai;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace FitLife360.Tests.Services
{
    /// <summary>The assistant without a database and without a real model.</summary>
    [TestClass]
    public class AiServicesTests
    {
        private static readonly Actor Me = new Actor("user-me", "Asha Private", new string[0]);
        private static readonly Actor Other = new Actor("user-other", "Other", new string[0]);

        internal static AiSettings Settings(params string[] changes)
        {
            var values = new Dictionary<string, string>
            {
                ["Ai.Enabled"] = "true", ["Ai.Provider"] = "Ollama", ["Ai.Ollama.BaseUrl"] = "http://127.0.0.1:11434", ["Ai.Ollama.Model"] = "qwen3.5:4b",
                ["Ai.Ollama.ContextTokens"] = "4096", ["Ai.Ollama.KeepAlive"] = "10m", ["Ai.MaxAnswerTokens"] = "400", ["Ai.FirstTextTimeoutSeconds"] = "5",
                ["Ai.TotalTimeoutSeconds"] = "10", ["Ai.MessagesPerHour"] = "20", ["Ai.MessagesPerDay"] = "60", ["Ai.MaxRunning"] = "1", ["Ai.MaxWaiting"] = "4", ["Ai.Languages"] = "en"
            };
            for (var i = 0; i < changes.Length; i += 2)
            {
                values[changes[i]] = changes[i + 1];
            }

            return AiSettings.Read(key => values.TryGetValue(key, out var value) ? value : null);
        }

        internal sealed class FakeProvider : IAiProvider
        {
            public bool IsLocal { get; set; } = true;

            public List<AiRequest> Requests { get; } = new List<AiRequest>();

            public Func<Func<string, Task>, CancellationToken, Task<AiResponse>> Answer { get; set; } = async (onText, cancel) =>
            {
                await onText("Drink ");
                await onText("water.");
                return new AiResponse { Text = "Drink water.", PromptTokens = 11, AnswerTokens = 3 };
            };

            public Task<AiResponse> ChatAsync(AiRequest request, Func<string, Task> onText, CancellationToken cancel)
            {
                Requests.Add(request);
                return Answer(onText, cancel);
            }

            public static Func<Func<string, Task>, CancellationToken, Task<AiResponse>> Fails(AiErrorKind error) => (onText, cancel) => Task.FromResult(new AiResponse { Error = error });
        }

        private sealed class FakeModule : IAiModule
        {
            public string Key => AiTopics.General;

            public string InstructionsFor(string languages) => "Rules";

            public Task<AiContext> GetContextAsync(AiQuestion question, Actor actor)
            {
                return Task.FromResult(question.UseMyRecords ? new AiContext { Text = "Weight: 70 kg", UsedLabel = "Used your weight.", IsPersonal = true } : AiContext.None);
            }
        }

        private readonly FakeProvider _provider = new FakeProvider();
        private readonly AiConversationStore _store = new AiConversationStore(TimeSpan.FromMinutes(30));
        private DateTime _now = new DateTime(2027, 1, 10, 10, 0, 0, DateTimeKind.Utc);
        private AiSettings _settings = Settings();
        private AiRequestLimiter _limiter;

        private AiChatService Chat()
        {
            _limiter = _limiter ?? new AiRequestLimiter(_settings, () => _now);
            return new AiChatService(_settings, _provider, _store, _limiter, new FakeModule());
        }

        private Task<AiChatResult> Ask(string text, string conversation = null, Actor actor = null, bool records = false, StringBuilder shown = null, CancellationToken cancel = default(CancellationToken))
        {
            return Chat().AskAsync(new AiQuestion { Text = text, ConversationId = conversation, UseMyRecords = records }, actor ?? Me,
                piece => { shown?.Append(piece); return Task.CompletedTask; }, cancel);
        }

        // ---- Settings

        [TestMethod]
        public void Settings_AreOffByDefault_AndWrongValuesSwitchOff()
        {
            Assert.IsFalse(AiSettings.Read(key => null).Enabled);
            Assert.AreEqual(0, AiSettings.Read(key => null).Errors.Count);
            Assert.IsTrue(Settings().Enabled, string.Join(" ", Settings().Errors));
            foreach (var bad in new[]
            {
                new[] { "Ai.Enabled", "yes" }, new[] { "Ai.Provider", "Other" }, new[] { "Ai.Ollama.Model", "" }, new[] { "Ai.Ollama.Model", "qwen3.5:cloud" }, new[] { "Ai.Ollama.Model", "gpt-oss:120b-cloud" },
                new[] { "Ai.Ollama.BaseUrl", "http://192.168.1.5:11434" }, new[] { "Ai.Ollama.BaseUrl", "http://example.com" }, new[] { "Ai.Ollama.BaseUrl", "https://name:secret@example.com" },
                new[] { "Ai.Ollama.BaseUrl", "file:///c:/x" }, new[] { "Ai.MaxAnswerTokens", "3000" }, new[] { "Ai.MaxRunning", "0" }, new[] { "Ai.MessagesPerHour", "many" }
            })
            {
                var settings = Settings(bad);
                Assert.IsFalse(settings.Enabled, string.Join("=", bad));
                Assert.AreNotEqual(0, settings.Errors.Count);
                Assert.IsFalse(string.Join(" ", settings.Errors).Contains("secret"));
            }

            Assert.IsTrue(Settings("Ai.Ollama.BaseUrl", "https://ai.example.com").Enabled);
        }

        // ---- Chat

        [TestMethod]
        public async Task Answer_IsStreamed_AndHistoryIsSentNextTime()
        {
            var shown = new StringBuilder();
            var first = await Ask("  Question one\r\nline two ", shown: shown);
            Assert.AreEqual(AiErrorKind.None, first.Error);
            Assert.AreEqual("Drink water.", shown.ToString());
            Assert.IsNull(first.UsedLabel);
            var second = await Ask("Question two", first.ConversationId);
            Assert.AreEqual(first.ConversationId, second.ConversationId);
            Assert.IsFalse(second.Restarted);

            var sent = _provider.Requests[1].Messages;
            CollectionAssert.AreEqual(new[] { AiRole.System, AiRole.User, AiRole.Assistant, AiRole.User }, sent.Select(m => m.Role).ToArray());
            Assert.AreEqual("Question one\nline two", sent[1].Content);
            Assert.AreEqual("Question two", sent[3].Content);
            Assert.AreEqual(4, _store.Find(Me.UserId).Messages.Count);
        }

        [TestMethod]
        public async Task Conversation_IsNotVisibleToAnotherPerson()
        {
            var mine = await Ask("My secret question", records: true);
            var theirs = await Ask("Hello", mine.ConversationId, Other);
            Assert.IsTrue(theirs.Restarted);
            Assert.AreNotEqual(mine.ConversationId, theirs.ConversationId);
            Assert.IsFalse(_provider.Requests[1].Messages.Any(m => m.Content.Contains("secret") || m.Content.Contains("70 kg")));
            Assert.IsFalse(_provider.Requests[1].ContainsPersonalData);
            Assert.AreEqual(2, _store.Find(Me.UserId).Messages.Count);
        }

        [TestMethod]
        public async Task History_IsLimitedByCountAndSize()
        {
            _settings = Settings("Ai.Ollama.ContextTokens", "2048", "Ai.Languages", "en,te");
            string id = null;
            for (var i = 0; i < 12; i++)
            {
                id = (await Ask("Question " + i, id)).ConversationId;
            }

            Assert.AreEqual(10, _provider.Requests.Last().Messages.Count); // rules + 8 + question
            Assert.AreEqual("Question 7", _provider.Requests.Last().Messages[1].Content);

            var telugu = new string('అ', 1000);
            for (var i = 0; i < 3; i++)
            {
                await Ask(telugu, id);
            }

            // Three long questions do not fit together: the new one and one earlier are sent.
            Assert.AreEqual(2, _provider.Requests.Last().Messages.Count(m => m.Content == telugu));
        }

        [TestMethod]
        public void Conversation_KeepsAtMost40Messages_AndExpires()
        {
            var conversation = new AiConversation();
            for (var i = 0; i < 25; i++)
            {
                conversation.Add("q" + i, new AiChatMessage { Text = "a" + i });
            }

            Assert.AreEqual(40, conversation.Messages.Count);
            Assert.AreEqual("q5", conversation.Messages[0].Text);

            using (var store = new AiConversationStore(TimeSpan.FromMilliseconds(300)))
            {
                store.Start("a");
                Assert.IsNotNull(store.Find("a"));
                Thread.Sleep(1500);
                Assert.IsNull(store.Find("a"));
            }
        }

        [TestMethod]
        public async Task ClearedConversation_DoesNotComeBackWithARunningAnswer()
        {
            var finish = new TaskCompletionSource<bool>();
            _provider.Answer = async (onText, cancel) =>
            {
                await finish.Task;
                return new AiResponse { Text = "Late" };
            };
            var running = Ask("Question");
            _store.Clear(Me.UserId);
            finish.SetResult(true);
            Assert.AreEqual(AiErrorKind.None, (await running).Error);
            Assert.IsNull(_store.Find(Me.UserId));
        }

        [TestMethod]
        public async Task Records_AreSentOnlyWhenSwitchedOn_AndNeverToTheCloud()
        {
            await Ask("Hello");
            Assert.IsFalse(_provider.Requests[0].Messages.Any(m => m.Content.Contains("70 kg")));
            var with = await Ask("Hello", records: true);
            Assert.AreEqual("Used your weight.", with.UsedLabel);
            StringAssert.Contains(_provider.Requests[1].Messages.Last().Content, "70 kg");
            Assert.IsTrue(_provider.Requests[1].ContainsPersonalData);

            _provider.IsLocal = false;
            Assert.IsNotNull((await Ask("Hello", records: true)).ErrorMessage);
            Assert.IsNotNull((await Ask("Switch is off, but earlier answers used records", (await AskLocally()).ConversationId)).ErrorMessage);
            Assert.AreEqual(3, _provider.Requests.Count, "A cloud provider received private records");
            Assert.AreEqual(AiErrorKind.None, (await Ask("New chat without records")).Error);

            async Task<AiChatResult> AskLocally()
            {
                _provider.IsLocal = true;
                var result = await Ask("Hello", records: true);
                _provider.IsLocal = false;
                return result;
            }
        }

        [TestMethod]
        public async Task InvalidAndDisabled_DoNotReachTheProvider()
        {
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask("  ")).Error);
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask(null)).Error);
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask(new string('x', 1001))).Error);
            _settings = AiSettings.Read(key => null);
            Assert.AreEqual(AiErrorKind.Disabled, (await new AiChatService(_settings, null, _store, null, new FakeModule()).AskAsync(new AiQuestion { Text = "Hi" }, Me, null, CancellationToken.None)).Error);
            Assert.AreEqual(0, _provider.Requests.Count);
        }

        [TestMethod]
        public async Task Failure_IsNotSaved_AndDoesNotCount()
        {
            _settings = Settings("Ai.MessagesPerHour", "1");
            foreach (var error in new[] { AiErrorKind.Unavailable, AiErrorKind.ModelMissing, AiErrorKind.Timeout, AiErrorKind.BadResponse })
            {
                _provider.Answer = FakeProvider.Fails(error);
                var result = await Ask("Question");
                Assert.AreEqual(error, result.Error);
                Assert.IsFalse(string.IsNullOrEmpty(result.ErrorMessage));
                Assert.AreEqual(0, _store.Find(Me.UserId).Messages.Count);
            }

            _provider.Answer = new FakeProvider().Answer;
            Assert.AreEqual(AiErrorKind.None, (await Ask("Question")).Error);
        }

        [TestMethod]
        public async Task StoppedAnswer_KeepsItsText()
        {
            _provider.Answer = async (onText, cancel) =>
            {
                await onText("Half. And");
                await onText(" the unfinished");
                return new AiResponse { Text = "Half. And the unfinished", Error = AiErrorKind.Cancelled };
            };
            await Ask("Question");
            var saved = _store.Find(Me.UserId).Messages;
            Assert.AreEqual("Half. ", saved[1].Text);
            Assert.IsTrue(saved[1].WasCutOff);
        }

        // ---- Limits

        [TestMethod]
        public async Task HourAndDayLimits_StateWhenToTryAgain()
        {
            _settings = Settings("Ai.MessagesPerHour", "2", "Ai.MessagesPerDay", "3");
            await Ask("1");
            _now = _now.AddMinutes(10);
            await Ask("2");
            var refused = await Ask("3");
            Assert.AreEqual(AiErrorKind.LimitReached, refused.Error);
            StringAssert.Contains(refused.ErrorMessage, "16:31 on 10 Jan"); // 10:00 UTC + 1 hour in India time, next minute
            Assert.AreEqual(AiErrorKind.None, (await Ask("3", actor: Other)).Error);

            _now = _now.AddHours(1);
            Assert.AreEqual(AiErrorKind.None, (await Ask("3")).Error);
            _now = _now.AddHours(2);
            StringAssert.Contains((await Ask("4")).ErrorMessage, "on 11 Jan");
            _now = _now.AddDays(1);
            Assert.AreEqual(AiErrorKind.None, (await Ask("4")).Error);
        }

        [TestMethod]
        public async Task OneAnswerForEachPerson_AndAFullQueueIsRefused()
        {
            _settings = Settings("Ai.MaxWaiting", "1");
            var finish = new TaskCompletionSource<bool>();
            _provider.Answer = async (onText, cancel) =>
            {
                await finish.Task;
                return new AiResponse { Text = "Done" };
            };
            var running = Ask("1");
            var waiting = Ask("2", actor: Other);
            Assert.AreEqual(1, _provider.Requests.Count);
            Assert.AreEqual(AiErrorKind.Busy, (await Ask("again")).Error);
            Assert.AreEqual(AiErrorKind.Busy, (await Ask("3", actor: new Actor("user-third", "T", null))).Error);
            finish.SetResult(true);
            Assert.AreEqual(AiErrorKind.None, (await running).Error);
            Assert.AreEqual(AiErrorKind.None, (await waiting).Error);
            Assert.AreEqual(AiErrorKind.None, (await Ask("again")).Error);
        }

        [TestMethod]
        public async Task LeavingTheQueue_FreesThePlace()
        {
            var finish = new TaskCompletionSource<bool>();
            _provider.Answer = async (onText, cancel) =>
            {
                await finish.Task;
                return new AiResponse { Text = "Done" };
            };
            var running = Ask("1");
            using (var closed = new CancellationTokenSource())
            {
                var waiting = Ask("2", actor: Other, cancel: closed.Token);
                closed.Cancel();
                Assert.AreEqual(AiErrorKind.Cancelled, (await waiting).Error);
            }

            finish.SetResult(true);
            await running;
            Assert.AreEqual(AiErrorKind.None, (await Ask("2", actor: Other)).Error);
        }

        // ---- Safety and privacy

        [TestMethod]
        public async Task Emergencies_GetTheFixedMessage_WithoutTheModel()
        {
            foreach (var question in new[]
            {
                "I have chest pain after running", "I can’t breathe properly", "my father fainted", "Is this a HEART ATTACK?", "I took an overdose", "seene me dard ho raha hai", "gunde noppi vasthundi",
                "मेरे सीने में दर्द है", "मुझे सांस लेने में तकलीफ है", "నాకు ఛాతీ నొప్పి వస్తోంది", "గుండెపోటు లక్షణాలు"
            })
            {
                var notice = (await Ask(question)).Notice;
                StringAssert.Contains(notice, "112", question);
                StringAssert.Contains(notice, "108", question);
            }

            foreach (var question in new[] { "I want to kill myself", "suicidal thoughts", "मैं आत्महत्या करना चाहता हूँ", "నాకు చనిపోవాలని ఉంది" })
            {
                StringAssert.Contains(AiEmergencyCheck.MessageFor(question), "14416", question);
            }

            foreach (var question in new[] { "How do I train my chest?", "Suggest a breathing exercise before sleep", "Best swimming stroke for beginners", "Is ghee healthy?", "सोने से पहले क्या खाऊँ?", "బరువు తగ్గడం ఎలా?" })
            {
                Assert.IsNull(AiEmergencyCheck.MessageFor(question), question);
            }

            Assert.AreEqual(0, _provider.Requests.Count);
        }

        private sealed class MemoryListener : TraceListener
        {
            public StringBuilder Text { get; } = new StringBuilder();

            public override void Write(string message)
            {
                lock (Text)
                {
                    Text.Append(message);
                }
            }

            public override void WriteLine(string message) => Write(message + "\n");
        }

        [TestMethod]
        public async Task Log_HasCountsButNoPrivateText()
        {
            var log = new MemoryListener();
            AiChatService.Log.Listeners.Add(log);
            try
            {
                await Ask("My private question", records: true);
                _provider.Answer = FakeProvider.Fails(AiErrorKind.ModelMissing);
                await Ask("My private question");
            }
            finally
            {
                AiChatService.Log.Listeners.Remove(log);
            }

            var text = log.Text.ToString();
            StringAssert.Contains(text, "promptTokens=11 answerTokens=3");
            StringAssert.Contains(text, "model=qwen3.5:4b");
            foreach (var secret in new[] { "private question", "Drink water", "70 kg", Me.UserId, Me.DisplayName })
            {
                Assert.IsFalse(text.Contains(secret), secret);
            }
        }

        [TestMethod]
        public void RecordsSummary_HasTheTotals_AndNoNamesOrNotes()
        {
            var to = new DateTime(2027, 1, 10);
            var profile = new TrackingProfile { UserId = "user-me", HeightCm = 175, DailyWaterMl = 2000, WeeklyWorkoutMinutes = 150 };
            var none = new NutritionTotals(new FoodLogEntry[0]);
            var days = Enumerable.Range(0, 7).Select(i => new TrackingDay { Date = to.AddDays(i - 6), Nutrition = none, WaterMl = i < 2 ? 2100 : 0, WeightKg = i == 0 ? 76.2m : i == 6 ? 75.8m : (decimal?)null, Workouts = i == 3 ? 1 : 0, WorkoutMinutes = i == 3 ? 40 : 0 }).ToList();
            var period = new TrackingReport { From = to.AddDays(-6), To = to, Profile = profile, Days = days };
            var context = TrackingContextBuilder.Describe(new TrackingDashboard { Period = period, LatestWeight = new WeightEntry { UserId = "user-me", WeightKg = 75.8m, LoggedOn = to }, Bmi = 24.75m });

            foreach (var expected in new[] { "75.8 kg on 10 Jan", "-0.4 kg", "BMI: 24.8", "Goal reached on 2 of 7 days", "Average on those days: 2100 ml", "1 on 1 of 7 days, 40 minutes", "Weekly goal of 150 minutes of exercise: not reached, with 40.", "Nothing recorded for: food diary" })
            {
                StringAssert.Contains(context.Text, expected);
            }

            Assert.IsFalse(context.Text.Contains("user-me"));
            Assert.AreEqual("Used your weight, water and workouts, 4 Jan to 10 Jan.", context.UsedLabel);
            Assert.IsTrue(context.IsPersonal);

            var empty = new TrackingReport { From = period.From, To = to, Profile = new TrackingProfile(), Days = days.Select(d => new TrackingDay { Date = d.Date, Nutrition = none }).ToList() };
            Assert.AreEqual("No records found for 4 Jan to 10 Jan.", TrackingContextBuilder.Describe(new TrackingDashboard { Period = empty }).UsedLabel);
        }

        // ---- Ollama client, against a real local HTTP server

        private static readonly AiRequest Hello = new AiRequest { Messages = new[] { new AiMessage(AiRole.System, "Rules"), new AiMessage(AiRole.User, "नमस्ते") } };

        private static string Piece(string text) => "{\"message\":{\"role\":\"assistant\",\"content\":\"" + text + "\"},\"done\":false}";

        private static async Task<AiResponse> Call(FakeOllama server, StringBuilder shown = null, CancellationToken cancel = default(CancellationToken), params string[] changes)
        {
            var settings = Settings(new[] { "Ai.Ollama.BaseUrl", server.Url }.Concat(changes).ToArray());
            return await new OllamaProvider(settings).ChatAsync(Hello, piece => { shown?.Append(piece); return Task.CompletedTask; }, cancel);
        }

        [TestMethod]
        public async Task Ollama_ReadsPieces_AndSendsTheSettings()
        {
            using (var server = new FakeOllama("200 OK", new[] { Piece("తె"), Piece("లుగు"), "{\"message\":{\"content\":\"\"},\"done\":true,\"done_reason\":\"length\",\"prompt_eval_count\":20,\"eval_count\":400}" }))
            {
                var shown = new StringBuilder();
                var response = await Call(server, shown);
                Assert.AreEqual(AiErrorKind.None, response.Error);
                Assert.AreEqual("తెలుగు", response.Text);
                Assert.AreEqual("తెలుగు", shown.ToString());
                Assert.IsTrue(response.WasCutOff);
                Assert.AreEqual(20, response.PromptTokens);
                Assert.AreEqual(400, response.AnswerTokens);

                StringAssert.StartsWith(server.Requests[0], "POST /api/chat ");
                var body = JObject.Parse(server.Requests[0].Substring(server.Requests[0].IndexOf('{')));
                Assert.AreEqual("qwen3.5:4b", (string)body["model"]);
                Assert.IsFalse((bool)body["think"]);
                Assert.AreEqual("system", (string)body["messages"][0]["role"]);
                Assert.AreEqual("नमस्ते", (string)body["messages"][1]["content"]);
                Assert.AreEqual(4096, (int)body["options"]["num_ctx"]);
                Assert.AreEqual(400, (int)body["options"]["num_predict"]);
            }
        }

        [TestMethod]
        public async Task Ollama_FailuresBecomeResults()
        {
            foreach (var test in new[]
            {
                Tuple.Create("404 Not Found", new[] { "{\"error\":\"model not found\"}" }, AiErrorKind.ModelMissing),
                Tuple.Create("503 Service Unavailable", new[] { "{\"error\":\"busy\"}" }, AiErrorKind.Busy),
                Tuple.Create("500 Internal Server Error", new[] { "{}" }, AiErrorKind.BadResponse),
                Tuple.Create("307 Temporary Redirect", new[] { "{}" }, AiErrorKind.BadResponse),
                Tuple.Create("200 OK", new[] { "not json" }, AiErrorKind.BadResponse),
                Tuple.Create("200 OK", new[] { Piece("Half"), "{\"error\":\"crashed\"}" }, AiErrorKind.BadResponse),
                Tuple.Create("200 OK", new[] { Piece("Half") }, AiErrorKind.BadResponse),
                Tuple.Create("200 OK", new[] { "{\"done\":true,\"done_reason\":\"stop\"}" }, AiErrorKind.BadResponse)
            })
            {
                using (var server = new FakeOllama(test.Item1, test.Item2))
                {
                    Assert.AreEqual(test.Item3, (await Call(server)).Error, test.Item1 + " " + test.Item2[0]);
                }
            }

            // A port that was free a moment ago: nothing answers there.
            var unused = new TcpListener(IPAddress.Loopback, 0);
            unused.Start();
            var port = ((IPEndPoint)unused.LocalEndpoint).Port;
            unused.Stop();
            var settings = Settings("Ai.Ollama.BaseUrl", "http://127.0.0.1:" + port);
            Assert.AreEqual(AiErrorKind.Unavailable, (await new OllamaProvider(settings).ChatAsync(Hello, t => Task.CompletedTask, CancellationToken.None)).Error);
        }

        [TestMethod]
        public async Task Ollama_TimesOut_BeforeAndDuringTheAnswer()
        {
            using (var server = new FakeOllama("200 OK", new string[0], 20000))
            {
                Assert.AreEqual(AiErrorKind.Timeout, (await Call(server, null, default(CancellationToken), "Ai.FirstTextTimeoutSeconds", "1")).Error);
                Assert.IsTrue(server.WaitUntilClientLeft(), "The connection stayed open, so the model would keep working");
            }

            using (var server = new FakeOllama("200 OK", new[] { Piece("Half") }, 20000))
            {
                var response = await Call(server, null, default(CancellationToken), "Ai.TotalTimeoutSeconds", "2");
                Assert.AreEqual(AiErrorKind.Timeout, response.Error);
                Assert.AreEqual("Half", response.Text);
            }
        }

        [TestMethod]
        public async Task Ollama_Stop_ClosesTheConnection()
        {
            using (var stop = new CancellationTokenSource())
            using (var server = new FakeOllama("200 OK", new[] { Piece("Half") }, 20000))
            {
                stop.CancelAfter(800);
                var response = await Call(server, null, stop.Token);
                Assert.AreEqual(AiErrorKind.Cancelled, response.Error);
                Assert.AreEqual("Half", response.Text);
                Assert.IsTrue(server.WaitUntilClientLeft(), "The connection stayed open, so the model would keep working");
            }
        }
    }
}
