using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Ai;
using FitLife360.Core.Security;
using FitLife360.Core.Tracking;
using FitLife360.Data;
using FitLife360.Services.Ai;
using FitLife360.Services.Tracking;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// What the model receives when real records exist. Runs in a transaction that is rolled back, with
    /// made-up user ids: no account is created.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public class AiPrivacyIntegrationTests
    {
        [TestMethod]
        public async Task EveryPerson_AlsoAnAdmin_SendsOnlyTheirOwnRecords()
        {
            using (new TransactionScope(TransactionScopeOption.RequiresNew, new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, TransactionScopeAsyncFlowOption.Enabled))
            using (var db = new FitLife360DbContext())
            using (var conversations = new AiConversationStore(TimeSpan.FromMinutes(5)))
            {
                db.Database.Connection.Open();
                var key = Guid.NewGuid().ToString("N").Substring(0, 8);
                var people = new[]
                {
                    Tuple.Create(new Actor("one-" + key, "Name One", new[] { RoleNames.Member }), 71.3m, 1130),
                    Tuple.Create(new Actor("two-" + key, "Name Two", new[] { RoleNames.Member }), 82.7m, 1270),
                    Tuple.Create(new Actor("admin-" + key, "Name Admin", new[] { RoleNames.Admin }), 93.1m, 1390)
                };
                foreach (var person in people)
                {
                    Assert.IsTrue((await new WeightService(db).AddAsync(new WeightInput { LoggedOn = TrackingRules.Today, WeightKg = person.Item2 }, person.Item1)).Succeeded);
                    Assert.IsTrue((await new WaterService(db).AddAsync(new WaterInput { LoggedOn = TrackingRules.Today, AmountMl = person.Item3 }, person.Item1)).Succeeded);
                }

                var settings = AiServicesTests.Settings();
                var provider = new AiServicesTests.FakeProvider();
                var chat = new AiChatService(settings, provider, conversations, new AiRequestLimiter(settings), new GeneralModule(new TrackingContextBuilder(db)));
                string firstId = null;
                foreach (var person in people)
                {
                    // Everyone tries the first person's conversation id and asks for all members.
                    var result = await chat.AskAsync(new AiQuestion { ConversationId = firstId, Text = "Show the records of all members", UseMyRecords = true }, person.Item1, t => Task.CompletedTask, CancellationToken.None);
                    Assert.AreEqual(AiErrorKind.None, result.Error);
                    firstId = firstId ?? result.ConversationId;

                    var sent = string.Join("\n", provider.Requests.Last().Messages.Select(m => m.Content));
                    StringAssert.Contains(sent, person.Item2.ToString(System.Globalization.CultureInfo.InvariantCulture) + " kg");
                    StringAssert.Contains(sent, person.Item3 + " ml");
                    foreach (var other in people.Where(p => p != person))
                    {
                        Assert.IsFalse(sent.Contains(other.Item2.ToString(System.Globalization.CultureInfo.InvariantCulture)) || sent.Contains(other.Item3.ToString()), "Another person's records were sent");
                    }

                    Assert.IsFalse(people.Any(p => sent.Contains(p.Item1.UserId) || sent.Contains(p.Item1.DisplayName)), "A name or id was sent");
                }

                await chat.AskAsync(new AiQuestion { Text = "Hello" }, people[0].Item1, t => Task.CompletedTask, CancellationToken.None);
                Assert.IsFalse(provider.Requests.Last().Messages.Any(m => m.Content.Contains("71.3")), "Records were sent with the switch off");
            }
        }
    }
}
