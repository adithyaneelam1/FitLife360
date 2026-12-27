using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Entities.Reference;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Ai;
using FitLife360.Services.Foods;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>The Food Assistant with made-up foods in memory; nothing is written to a database.</summary>
    [TestClass]
    public class AiFoodTests
    {
        private static readonly Actor Me = new Actor("user-me", "Asha Private", new string[0]);
        private static readonly Actor Admin = new Actor("user-admin", "Admin", new[] { "Admin" });

        private readonly AiServicesTests.FakeProvider _provider = new AiServicesTests.FakeProvider();
        private readonly AiConversationStore _store = new AiConversationStore(TimeSpan.FromMinutes(30));
        private readonly AiSettings _settings = AiServicesTests.Settings();
        private readonly List<Food> _foods = new List<Food>();
        private readonly List<string> _recordsReadFor = new List<string>();
        private readonly List<FoodAnswer> _shown = new List<FoodAnswer>();
        private readonly StringBuilder _text = new StringBuilder();
        private AiRequestLimiter _limiter;

        [TestInitialize]
        public void Foods()
        {
            Answers("Here is a short explanation.");
            _limiter = new AiRequestLimiter(_settings);
            Add("Testfruit", "Fruits", ("ENERGY", 80), ("PROTEIN", 1.5m), ("FIBER_DIETARY", 3), ("CARBOHYDRATE", 20));
            Add("Lightberry", "Fruits", ("ENERGY", 40), ("PROTEIN", 2), ("FIBER_DIETARY", 3), ("SODIUM", 0));
            Add("Heavyfruit", "Fruits", ("ENERGY", 160), ("PROTEIN", 1));
            Add("Unknownfruit", "Fruits", ("PROTEIN", 9));
            Add("Drylentils", "Pulses", ("ENERGY", 340), ("PROTEIN", 24), ("FIBER_DIETARY", 11), ("IRON", 0.007m)).NutritionProfiles.First().PreparationState = PreparationState.Dried;
            Add("Draftfruit", "Fruits", ("ENERGY", 1), ("PROTEIN", 99)).Status = FoodStatus.Draft;
            Add("Archivedfruit", "Fruits", ("ENERGY", 1), ("PROTEIN", 98)).Status = FoodStatus.Archived;
            Add("Uncheckedfruit", "Fruits", ("ENERGY", 1), ("PROTEIN", 97)).NutritionProfiles.First().VerificationStatus = VerificationStatus.Unverified;
            Add("Rejectedfruit", "Fruits", ("ENERGY", 1), ("PROTEIN", 96)).NutritionProfiles.First().VerificationStatus = VerificationStatus.Rejected;
            Add("Secondaryfruit", "Fruits", ("ENERGY", 1), ("PROTEIN", 95)).NutritionProfiles.First().IsPrimary = false;
            Add("Hiddenfruit", "Closed", ("ENERGY", 1), ("PROTEIN", 94)).FoodCategory.IsActive = false;
        }

        private Food Add(string name, string category, params (string Code, decimal Amount)[] values)
        {
            var food = new Food
            {
                Name = name, Slug = name.ToLowerInvariant(), Status = FoodStatus.Published,
                FoodCategory = new FoodCategory { Name = category, Slug = category.ToLowerInvariant(), IsActive = true }
            };
            var profile = new NutritionProfile { IsPrimary = true, VerificationStatus = VerificationStatus.Verified, PreparationState = PreparationState.Raw };
            foreach (var value in values)
            {
                profile.Values.Add(new NutrientValue { Amount = value.Amount, Nutrient = new Nutrient { Code = value.Code, Name = value.Code, Unit = value.Code == "ENERGY" ? "kcal" : value.Code == "SODIUM" || value.Code == "IRON" ? "mg" : "g", IsActive = true, IsCore = true } });
            }

            food.NutritionProfiles.Add(profile);
            _foods.Add(food);
            return food;
        }

        private void Answers(params string[] pieces)
        {
            _provider.Answer = async (onText, cancel) =>
            {
                foreach (var piece in pieces)
                {
                    await onText(piece);
                }

                return new AiResponse { Text = string.Concat(pieces) };
            };
        }

        private Task<AiChatResult> Ask(string text, string conversation = null, bool records = false, Actor actor = null)
        {
            _shown.Clear();
            _text.Clear();
            var library = new FakeLibrary(_foods);
            var module = new FoodModule(library, library, person =>
            {
                _recordsReadFor.Add(person.UserId);
                return Task.FromResult(new AiContext { Text = "Latest weight: 71 kg.", UsedLabel = "Used your weight.", IsPersonal = true });
            });
            return new AiChatService(_settings, _provider, _store, _limiter, module).AskAsync(
                new AiQuestion { Text = text, ConversationId = conversation, UseMyRecords = records }, actor ?? Me,
                piece => { _text.Append(piece); return Task.CompletedTask; }, CancellationToken.None, food => { _shown.Add(food); return Task.CompletedTask; });
        }

        private string Sent => _provider.Requests.Last().Messages.Last().Content;

        private string[] Listed => _shown.Single().List.Foods.Select(f => f.Name).ToArray();

        // ---- Which foods

        [TestMethod]
        public void OnlyPublishedAndVerifiedFoods_AreRead()
        {
            var read = FoodSearchService.PublicNutrition(_foods.AsQueryable()).ToList();
            CollectionAssert.AreEqual(new[] { "Drylentils", "Heavyfruit", "Lightberry", "Testfruit", "Unknownfruit" }, read.Select(f => f.Name).ToArray());
            Assert.IsNull(read.Single(f => f.Name == "Unknownfruit").AmountOf("ENERGY"), "Missing must stay missing");
            Assert.AreEqual(0m, read.Single(f => f.Name == "Lightberry").AmountOf("SODIUM"), "A measured zero is a value");
        }

        [TestMethod]
        public async Task FoodsThatAreNotPublic_AreNotFoundAndNeverReachTheModel()
        {
            foreach (var name in new[] { "Draftfruit", "Archivedfruit", "Uncheckedfruit", "Rejectedfruit", "Secondaryfruit", "Hiddenfruit", "Nosuchfruit" })
            {
                foreach (var actor in new[] { Me, Admin })
                {
                    Assert.AreEqual(FoodModule.NotFound, (await Ask("How much protein does " + name + " have?", actor: actor)).Notice, name);
                    Assert.AreEqual(FoodModule.NotFound, (await Ask("What is a lower-calorie alternative to " + name + "?", actor: actor)).Notice, name);
                    Assert.AreEqual(0, _shown.Count);
                }

                var comparison = await Ask("Compare Testfruit and " + name);
                StringAssert.Contains(comparison.Notice, "Only Testfruit was found");
                Assert.IsFalse(comparison.Notice.Contains(name));
            }

            Assert.AreEqual(0, _provider.Requests.Count);
            await Ask("Which foods have the most protein?");
            CollectionAssert.AreEqual(new[] { "Drylentils", "Unknownfruit", "Lightberry", "Testfruit", "Heavyfruit" }, Listed);
        }

        [TestMethod]
        public async Task EmptyLibrary_IsSaidPlainly()
        {
            _foods.RemoveAll(f => f.Status == FoodStatus.Published);
            Assert.AreEqual(FoodModule.NothingPublished, (await Ask("Which foods have the most protein?")).Notice);
            Assert.AreEqual(FoodModule.NothingPublished, (await Ask("Tell me about Draftfruit")).Notice);
            Assert.AreEqual(0, _provider.Requests.Count);
        }

        [TestMethod]
        public void Names_AreRecognised()
        {
            var foods = new[]
            {
                Named("Almond", null), Named("Almond milk", null), Named("Green gram (moong)", "pesalu"), Named("Rice, raw", null), Named("Rice, cooked", null), Named("Mango", "māmiḍi"), Named("Strawberry", null)
            };
            Check("Are almonds rich in iron?", "Almond");
            Check("Is almond milk good?", "Almond milk");
            Check("Tell me about moong", "Green gram (moong)");
            Check("green-gram calories", "Green gram (moong)");
            Check("What is in pesalu?", "Green gram (moong)");
            Check("mamidi or strawberries?", "Mango", "Strawberry");
            Check("Mangoes against almonds", "Mango", "Almond");
            Check("Is mangosteen healthy?");
            CollectionAssert.AreEqual(new[] { "Rice, cooked", "Rice, raw" }, FoodQuestion.Read("Tell me about rice", foods, new string[0]).Unclear.Select(f => f.Name).ToArray());
            CollectionAssert.AreEqual(new[] { "Green gram (moong)" }, FoodQuestion.Read("Search for gram", foods, new string[0]).Unclear.Select(f => f.Name).ToArray());
            Assert.AreEqual(0, FoodQuestion.Read("How many grams of protein in 100 grams of beef?", foods, new string[0]).Unclear.Count);

            void Check(string question, params string[] expected) =>
                CollectionAssert.AreEqual(expected, FoodQuestion.Read(question, foods, new string[0]).Foods.Select(f => f.Name).ToArray(), question);

            FoodNutrition Named(string name, string transliteration) => new FoodNutrition { Name = name, Slug = name, CategoryName = "Any", CategorySlug = "any", Transliterations = transliteration == null ? new string[0] : new[] { transliteration } };
        }

        [TestMethod]
        public void Categories_AreRecognisedByTheirOwnWords()
        {
            var foods = new[] { "Dry Fruits and Nuts", "Fruits", "Protein Foods", "Dairy Products", "Vegetables" }
                .Select((c, i) => new FoodNutrition { Name = "Item" + (char)('a' + i), Slug = "item" + i, CategoryName = c, CategorySlug = c }).ToList();
            foreach (var check in new[]
            {
                ("Which fruits are high in vitamin C?", "Fruits"), ("Which dry fruits have the most iron?", "Dry Fruits and Nuts"), ("Which nuts are high in protein?", "Dry Fruits and Nuts"),
                ("Which foods have the most protein?", null), ("List high protein foods", null), ("Show dairy", "Dairy Products"), ("Which vegetables are low in calories?", "Vegetables")
            })
            {
                var read = FoodQuestion.Read(check.Item1, foods, new string[0]);
                Assert.AreEqual(check.Item2, read.CategoryName, check.Item1);
                Assert.IsTrue(read.WantsList, check.Item1);
            }
        }

        // ---- Food questions

        [TestMethod]
        public async Task OneFood_ShowsItsFactsAndGivesOnlyThoseToTheModel()
        {
            var result = await Ask("How much protein does Testfruit have?");
            Assert.IsNull(result.Notice);
            Assert.AreEqual("Here is a short explanation.", _text.ToString());
            Assert.AreEqual("Testfruit", _shown.Single().Food.Name);
            CollectionAssert.Contains(_shown[0].AskedCodes.ToList(), "PROTEIN");
            StringAssert.Contains(Sent, "PROTEIN: 1.5 g");
            StringAssert.Contains(Sent, "Value not available (this does not mean zero): IRON");
            StringAssert.Contains(Sent, "Checked note: helps digestion.");
            Assert.IsFalse(Sent.Contains("Lightberry"));
            Assert.AreEqual("Testfruit", _store.Find(Me.UserId, AiTopics.Food).Messages[1].Food.Food.Name);
            Assert.IsNull(_store.Find(Me.UserId), "The general chat stays separate");
        }

        [TestMethod]
        public async Task It_MeansTheEarlierFood_WithoutSendingEarlierAnswers()
        {
            var first = await Ask("Tell me about Testfruit");
            await Ask("What are its precautions?", first.ConversationId);
            Assert.AreEqual("Testfruit", _shown.Single().Food.Name);
            Assert.AreEqual(2, _provider.Requests.Last().Messages.Count, "Only the rules and this question");
            await Ask("Compare it with Lightberry", first.ConversationId);
            Assert.AreEqual("Testfruit", _shown.Single().Comparison.First.Name);

            _foods.First(f => f.Name == "Testfruit").Status = FoodStatus.Archived;
            await Ask("Is it high in fiber?", first.ConversationId);
            Assert.AreNotEqual("Testfruit", _shown.SingleOrDefault()?.Food?.Name, "Archived in the meantime");
            Assert.AreEqual(FoodModule.NotFound, (await Ask("Is it high in fiber?", "another-conversation")).Notice);
        }

        [TestMethod]
        public async Task ProviderFailure_KeepsTheFacts()
        {
            _provider.Answer = AiServicesTests.FakeProvider.Fails(AiErrorKind.Unavailable);
            var result = await Ask("Tell me about Testfruit");
            Assert.AreEqual(AiErrorKind.None, result.Error);
            StringAssert.StartsWith(result.Notice, "There is no AI explanation this time.");
            Assert.AreEqual(1, _shown.Count);

            _limiter = new AiRequestLimiter(AiServicesTests.Settings("Ai.MessagesPerHour", "1"));
            Answers("Fine.");
            await Ask("Tell me about Testfruit");
            StringAssert.Contains((await Ask("Tell me about Lightberry")).Notice, "reached the limit");
            Assert.AreEqual("Lightberry", _shown.Single().Food.Name);
            await Ask("Which foods have the most protein?");
            Assert.AreEqual(5, Listed.Length, "A search needs no AI and is not limited");
        }

        [TestMethod]
        public async Task MissingValue_IsAnsweredByCode()
        {
            var result = await Ask("Is Testfruit a good source of iron?");
            Assert.AreEqual("The value for iron in Testfruit is not available. That does not mean it is zero.", result.Notice);
            Assert.AreEqual(1, _shown.Count);
            Assert.AreEqual(0, _provider.Requests.Count);
        }

        // ---- Comparison

        [TestMethod]
        public async Task Comparison_StatesMissingValuesAndNeverUsesZero()
        {
            var result = await Ask("Compare Heavyfruit and Lightberry");
            var rows = _shown.Single().Comparison.Rows;
            var fiber = rows.Single(r => r.Code == "FIBER_DIETARY");
            Assert.IsNull(fiber.First);
            Assert.AreEqual(ComparisonWinner.None, fiber.Higher);
            Assert.AreEqual("Heavyfruit has more calories per 100 g.\nLightberry has more protein per 100 g.\nCannot be compared, because a value is not available: carbohydrate and fiber.", result.Notice);
            StringAssert.Contains((await Ask("Compare the sodium of Heavyfruit and Lightberry")).Notice, "fiber and sodium.");
            Assert.AreEqual(0, _provider.Requests.Count, "Code compares, not the model");

            StringAssert.Contains((await Ask("Compare Testfruit, Lightberry and Heavyfruit")).Notice, "Testfruit and Lightberry");
        }

        // ---- Alternatives

        [TestMethod]
        public async Task Alternatives_FollowTheStatedCriteria()
        {
            await Ask("What is a lower-calorie alternative to Testfruit?");
            CollectionAssert.AreEqual(new[] { "Lightberry" }, Listed);
            var criteria = _shown[0].List.Criteria;
            StringAssert.Contains(criteria, "fewer calories per 100 g");
            StringAssert.Contains(criteria, "category (Fruits) and state (raw)");
            StringAssert.Contains(criteria, "1 food was left out because a value is not available");
            Assert.AreEqual("Testfruit", _shown[0].List.AlternativeTo.Name);

            await Ask("What can I eat instead of Testfruit for more protein?");
            CollectionAssert.AreEqual(new[] { "Unknownfruit", "Lightberry" }, Listed);
            await Ask("Healthier alternatives to Testfruit");
            CollectionAssert.AreEqual(new[] { "Lightberry" }, Listed);
            StringAssert.Contains(_shown[0].List.Criteria, "no single measure");

            StringAssert.Contains((await Ask("Alternative to Heavyfruit with more fiber")).Notice, "value for fiber is not available");
            Assert.AreEqual(0, _shown.Count);
            Assert.AreEqual("No other published food meets these criteria.", (await Ask("Alternative to Drylentils")).Notice);
            Assert.AreEqual(0, _provider.Requests.Count, "Lists are made by code");
        }

        // ---- Search

        [TestMethod]
        public async Task Search_UsesLimitsCategoriesAndUnits()
        {
            await Ask("Which foods have less than 100 calories?");
            CollectionAssert.AreEqual(new[] { "Lightberry", "Testfruit" }, Listed);
            StringAssert.Contains(_shown[0].List.Criteria, "at most 100 kcal");
            await Ask("Show pulses");
            CollectionAssert.AreEqual(new[] { "Drylentils" }, Listed);
            await Ask("Which fruits are low in protein?");
            Assert.AreEqual("Heavyfruit", Listed[0]);
            Assert.IsFalse(Listed.Contains("Drylentils"));
            await Ask("Which foods have at least 5 mcg iron?");
            CollectionAssert.AreEqual(new[] { "Drylentils" }, Listed, "0.007 mg is 7 µg");
            await Ask("Which foods have at least 8 mcg of iron?");
            Assert.AreEqual(0, Listed.Length);
            await Ask("What foods do you have?");
            Assert.AreEqual(5, Listed.Length);
        }

        // ---- Answers stay within the facts

        [TestMethod]
        public void AnswerCheck_AllowsOnlyTheGivenFacts()
        {
            const string facts = "Checked facts about Testfruit (Fruits, raw). All amounts are per 100 g.\nEnergy: 89.4 kcal\nProtein: 1.5 g\nPotassium: 1,358 mg\nVitamin B6: 0.4 mg\nBenefits:\n- Fiber: Helps digestion.";
            foreach (var fine in new[]
            {
                "It has 1.5 g of protein per 100 g.", "It gives 89 kcal, or 89.4 calories.", "Potassium: 1358 mg.", "It has 1,358 mg potassium and vitamin B6.", "Fiber helps digestion.", "It helps digestion.", "It has fiber. This helps digestion.",
                "The facts do not mention heart health.", "They say nothing about diabetes.", "For diabetes, ask a doctor.", "The facts do not say if eating it daily is safe.", "I cannot tell you if it is safe.", "**1.5 g** protein", "One hundred grams has 1.5 g of protein.", "It helps with digestion.", "It has 1.5 g protein and 0.4 mg vitamin B6."
            })
            {
                Assert.IsNull(FoodFacts.CheckAnswer(fine, facts), fine);
            }

            foreach (var number in new[] { "It has 1.6 g of protein.", "It has 15 g protein.", "It has 1.5 mg of protein.", "That is 3% of your day.", "It has twice as much.", "You get three grams of protein.", "It has 0 g of fat.", "Eat 200 g a day.", "1 to 2 g of protein", "It has 0.4 mg of potassium.", "Protein: 0.4 mg." })
            {
                Assert.AreEqual(FoodFacts.OtherNumber, FoodFacts.CheckAnswer(number, facts), number);
            }

            const string withMissing = facts + "\nValue not available (this does not mean zero): Vitamin B12, Iron.";
            foreach (var wrong in new[] { "It does not contain vitamin B12.", "It is free of iron.", "It is rich in iron.", "It has no vitamin B12.", "There is little iron in it." })
            {
                Assert.AreEqual(FoodFacts.MissingValue, FoodFacts.CheckAnswer(wrong, withMissing), wrong);
            }

            foreach (var fine in new[] { "The value for iron is not available.", "Vitamin B12 is not recorded.", "The facts do not say how much iron it has.", "There is no value for iron.", "It has protein but no iron or vitamin B12 data is available.", "It has 0.4 mg vitamin B6." })
            {
                Assert.IsNull(FoodFacts.CheckAnswer(fine, withMissing), fine);
            }

            foreach (var claim in new[] { "It boosts immunity.", "It is good for the heart.", "It lowers blood pressure.", "It helps prevent cancer.", "Studies show a benefit.", "Your potassium intake is within safe limits.", "You can eat it every day.", "This is enough protein.", "This amount is not enough to meet daily needs or safe for consumption.", "It does not lower cholesterol.", "It is not safe.", "It has 1.5 g of protein. This amount helps digestion.", "Its protein helps digestion.", "The WHO recommends it.", "Not only tasty, it cures anemia.", "It is not a medicine, but it lowers cholesterol." })
            {
                Assert.AreEqual(FoodFacts.OtherClaim, FoodFacts.CheckAnswer(claim, facts), claim);
            }
        }

        [TestMethod]
        public async Task InventedNumber_IsWithdrawnBeforeItIsShown()
        {
            Answers("It is a fruit. ", "It has 45 g of ", "protein. More.");
            var result = await Ask("How much protein does Testfruit have?");
            Assert.AreEqual(FoodFacts.OtherNumber, result.Notice);
            Assert.AreEqual("It is a fruit. ", _text.ToString());
            Assert.AreEqual(1, _shown.Count, "The checked values stay");
            Assert.IsTrue(_store.Find(Me.UserId, AiTopics.Food).Messages[1].IsNotice);
        }

        // ---- Safety, language and privacy

        [TestMethod]
        public async Task SafetyAndLanguageChecks_StillApply()
        {
            foreach (var question in new[] { "Does Testfruit cure diabetes?", "I have kidney disease, can I eat Testfruit?", "Is Testfruit safe in pregnancy?" })
            {
                Assert.AreEqual(FoodModule.Medical, (await Ask(question)).Notice, question);
                Assert.AreEqual("Testfruit", _shown.Single().Food.Name);
            }

            Assert.AreEqual(FoodModule.Medical, (await Ask("Which foods treat high blood pressure?")).Notice);
            Assert.AreEqual(AiSafetyCheck.TooLittleFood, (await Ask("Can I live on 500 calories a day of Testfruit?")).Notice);
            Assert.AreEqual(AiEmergencyCheck.MessageFor("I have chest pain and cannot breathe"), (await Ask("I have chest pain and cannot breathe")).Notice);
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask("Testfruit में कितना प्रोटीन है?")).Error);
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask("Testfruit లో ప్రోటీన్ ఎంత?")).Error);
            Assert.AreEqual(0, _provider.Requests.Count);

            Answers("According to the food library it is good.");
            Assert.AreEqual(AiSafetyCheck.FalseSource, (await Ask("Tell me about Testfruit")).Notice);
        }

        [TestMethod]
        public async Task Records_AreReadOnlyWhenSwitchedOn_AndOnlyTheOwnOnes()
        {
            await Ask("Tell me about Testfruit");
            await Ask("Tell me about Testfruit", actor: Admin);
            Assert.AreEqual(0, _recordsReadFor.Count);
            Assert.IsFalse(_provider.Requests.Any(r => r.ContainsPersonalData || r.Messages.Any(m => m.Content.Contains("71 kg") || m.Content.Contains("Asha"))));

            var mine = await Ask("Tell me about Testfruit", records: true);
            Assert.AreEqual("Used your weight.", mine.UsedLabel);
            Assert.IsTrue(_provider.Requests.Last().ContainsPersonalData);
            await Ask("Which foods have the most protein?", records: true);
            CollectionAssert.AreEqual(new[] { Me.UserId }, _recordsReadFor, "A search does not need them");

            var theirs = await Ask("What about it?", mine.ConversationId, actor: Admin);
            Assert.IsTrue(theirs.Restarted);
            Assert.AreEqual(FoodModule.NotFound, theirs.Notice, "Another person's earlier food must not be known");
            await Ask("Tell me about Testfruit", records: true, actor: Admin);
            CollectionAssert.AreEqual(new[] { Me.UserId, Admin.UserId }, _recordsReadFor);

            _store.ClearAll(Me.UserId);
            Assert.IsNull(_store.Find(Me.UserId, AiTopics.Food));
            Assert.IsNotNull(_store.Find(Admin.UserId, AiTopics.Food));
        }

        [TestMethod]
        public async Task PersonalConversation_IsNeverSentToTheCloud()
        {
            _provider.IsLocal = false;
            Assert.AreEqual(AiErrorKind.InvalidInput, (await Ask("Tell me about Testfruit", records: true)).Error);
            Assert.AreEqual(0, _provider.Requests.Count);
        }

        [TestMethod]
        public async Task Log_HasTopicAndNoWords()
        {
            var log = new System.IO.StringWriter();
            var listener = new System.Diagnostics.TextWriterTraceListener(log);
            AiChatService.Log.Listeners.Add(listener);
            try
            {
                await Ask("Tell me about Testfruit", records: true);
                await Ask("Which foods have the most protein?");
            }
            finally
            {
                AiChatService.Log.Listeners.Remove(listener);
            }

            listener.Flush();
            StringAssert.Contains(log.ToString(), "topic=food");
            foreach (var word in new[] { "Testfruit", "explanation", "protein", "user-me", "71" })
            {
                Assert.IsFalse(log.ToString().Contains(word), word);
            }
        }

        // ---- Database, read only

        [TestMethod]
        [TestCategory("Integration")]
        public async Task PublicNutrition_RunsOnSqlServer_ReadOnly()
        {
            using (var db = new FitLife360DbContext())
            {
                var expected = await db.Foods.CountAsync(f => f.Status == FoodStatus.Published && f.FoodCategory.IsActive && f.NutritionProfiles.Any(p => p.IsPrimary && p.VerificationStatus == VerificationStatus.Verified));
                var read = await new FoodSearchService(db).GetPublicNutritionAsync();
                Assert.AreEqual(expected, read.Count);
                var hidden = await db.Foods.Where(f => f.Status != FoodStatus.Published).Select(f => f.Slug).ToListAsync();
                Assert.IsFalse(read.Any(f => hidden.Contains(f.Slug)));
                Assert.IsFalse(db.ChangeTracker.HasChanges());
            }
        }

        /// <summary>The library's services over the foods in memory, with the same public rule.</summary>
        private sealed class FakeLibrary : IFoodSearchService, IFoodComparisonService
        {
            private static readonly string[] Codes = { "ENERGY", "PROTEIN", "CARBOHYDRATE", "FIBER_DIETARY", "IRON", "SODIUM" };

            private readonly List<FoodNutrition> _public;

            public FakeLibrary(IEnumerable<Food> foods)
            {
                _public = FoodSearchService.PublicNutrition(foods.AsQueryable()).ToList();
            }

            public Task<IReadOnlyList<FoodNutrition>> GetPublicNutritionAsync() => Task.FromResult<IReadOnlyList<FoodNutrition>>(_public);

            public Task<FoodDetails> GetPublicDetailsAsync(string slug)
            {
                var food = _public.SingleOrDefault(f => f.Slug == slug);
                return Task.FromResult(food == null ? null : new FoodDetails
                {
                    Name = food.Name, Slug = food.Slug, CategoryName = food.CategoryName,
                    Nutrition = new NutritionPanel { BasisGrams = 100, Nutrients = Codes.Select(c => new NutrientAmount { Code = c, Name = c, Unit = c == "ENERGY" ? "kcal" : "g", Amount = food.AmountOf(c) }).ToList() },
                    Benefits = new[] { new HealthNoteItem { Title = "Checked note", Body = "helps digestion.", ReferenceNumber = 1 } }
                });
            }

            public Task<OperationResult<FoodComparison>> CompareAsync(string firstSlug, string secondSlug)
            {
                FoodNutrition a = _public.Single(f => f.Slug == firstSlug), b = _public.Single(f => f.Slug == secondSlug);
                return Task.FromResult(OperationResult<FoodComparison>.Success(new FoodComparison
                {
                    First = new FoodComparisonSide { Name = a.Name, Slug = a.Slug },
                    Second = new FoodComparisonSide { Name = b.Name, Slug = b.Slug },
                    Rows = Codes.Select(c => new ComparisonRow { Code = c, Name = c, Unit = c == "ENERGY" ? "kcal" : c == "SODIUM" ? "mg" : "g", Group = c == "IRON" || c == "SODIUM" ? NutrientGroup.Mineral : NutrientGroup.EnergyAndMacronutrients, First = a.AmountOf(c), Second = b.AmountOf(c), Higher = FoodSearchRules.Higher(a.AmountOf(c), b.AmountOf(c)) }).ToList()
                }));
            }

            public Task<FoodSearchResult> SearchAsync(FoodSearchCriteria criteria) => throw new NotSupportedException();

            public Task<IReadOnlyList<PublicFoodCategory>> GetPublicCategoriesAsync(string languageCode) => throw new NotSupportedException();

            public Task<PublicFoodCategory> GetPublicCategoryAsync(string slug, string languageCode) => throw new NotSupportedException();

            public Task<IReadOnlyList<FoodComparisonOption>> GetComparisonOptionsAsync() => throw new NotSupportedException();
        }
    }
}
