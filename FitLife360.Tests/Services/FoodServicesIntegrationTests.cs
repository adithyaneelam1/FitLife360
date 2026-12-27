using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Ai;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Ai;
using FitLife360.Services.Foods;
using FitLife360.Services.Imports;
using FitLife360.Services.Nutrition;
using FitLife360.Services.Reference;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// Service-level tests against SQL Server. Each test runs in a TransactionScope that is rolled back.
    /// All amounts are arbitrary TEST numbers on throw-away "ZqTest" foods — never real nutrition data.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public class FoodServicesIntegrationTests
    {
        private static readonly Actor Admin1 = new Actor("test-admin-1", "Test Admin One", new[] { RoleNames.Admin });
        private static readonly Actor Admin2 = new Actor("test-admin-2", "Test Admin Two", new[] { RoleNames.Admin });
        private static readonly Actor Editor = new Actor("test-editor-1", "Test Editor", new[] { RoleNames.FoodEditor });
        private static readonly Actor Member = new Actor("test-member-1", "Test Member", new[] { RoleNames.Member });
        private static readonly Actor Trainer = new Actor("test-trainer-1", "Test Trainer", new[] { RoleNames.Trainer });

        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private FoodService _foods;
        private NutritionProfileService _profiles;
        private FoodSearchService _search;
        private FoodComparisonService _compare;
        private int _fruits, _vegetables, _te, _hi, _en, _ifct, _usda, _energy, _protein, _iron;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
                TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open(); // single connection: no DTC escalation

            _foods = new FoodService(_db);
            _profiles = new NutritionProfileService(_db);
            _search = new FoodSearchService(_db);
            _compare = new FoodComparisonService(_db);

            _fruits = _db.FoodCategories.Single(c => c.Slug == "fruits").Id;
            _vegetables = _db.FoodCategories.Single(c => c.Slug == "vegetables").Id;
            _en = _db.Languages.Single(l => l.Code == "en").Id;
            _te = _db.Languages.Single(l => l.Code == "te").Id;
            _hi = _db.Languages.Single(l => l.Code == "hi").Id;
            _ifct = _db.Sources.Single(s => s.ShortName == "IFCT 2017").Id;
            _usda = _db.Sources.Single(s => s.ShortName == "USDA FDC").Id;
            _energy = _db.Nutrients.Single(n => n.Code == "ENERGY").Id;
            _protein = _db.Nutrients.Single(n => n.Code == "PROTEIN").Id;
            _iron = _db.Nutrients.Single(n => n.Code == "IRON").Id;
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        // ------------------------------------------------------------------ helpers

        private static string Key() => Guid.NewGuid().ToString("N").Substring(0, 8);

        private static void Ok(OperationResult r) => Assert.IsTrue(r.Succeeded, r.ToString());

        private async Task<int> NewFoodAsync(string name, Actor actor = null, int? category = null)
        {
            var r = await _foods.CreateAsync(new FoodInput { CategoryId = category ?? _fruits, Name = name, Description = "Test description." }, actor ?? Editor);
            Ok(r);
            return r.Value;
        }

        private NutritionProfileInput Profile(int source, params (int nutrient, decimal? amount)[] values)
        {
            return new NutritionProfileInput
            {
                SourceId = source,
                SourceReference = "TEST-" + Key(),
                Values = values.ToDictionary(v => v.nutrient, v => v.amount)
            };
        }

        /// <summary>Builds a food that satisfies every publishing rule, then publishes it.</summary>
        private async Task<(int Id, string Slug, int ProfileId)> PublishedFoodAsync(string name, string telugu, string hindi, string hindiTranslit,
            int source, params (int nutrient, decimal? amount)[] values)
        {
            var id = await NewFoodAsync(name);
            Ok(await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _te, Name = telugu, IsPrimary = true }, Editor));
            Ok(await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _hi, Name = hindi, Transliteration = hindiTranslit, IsPrimary = true }, Editor));

            var profile = await _profiles.CreateAsync(id, Profile(source, values), Editor);
            Ok(profile);
            Ok(await _profiles.VerifyAsync(profile.Value, null, "Checked against source.", Admin1));
            Ok(await _foods.AddReferenceAsync(id, source, null, Editor));

            // Image upload is Step 4; insert the credited image row directly.
            _db.FoodImages.Add(new FoodImage { FoodId = id, FilePath = "Uploads/foods/fruits/test-" + Key() + ".jpg", ContentType = "image/jpeg", FileSizeBytes = 1, AltText = name, Credit = "Test", License = "Test", IsPrimary = true });
            await _db.SaveChangesAsync();

            Ok(await _foods.PublishAsync(id, Admin1));
            var slug = _db.Foods.Where(f => f.Id == id).Select(f => f.Slug).Single();
            return (id, slug, profile.Value);
        }

        private Task<FoodSearchResult> SearchAsync(string query, Action<FoodSearchCriteria> configure = null)
        {
            var c = new FoodSearchCriteria { Query = query, PageSize = 48 };
            configure?.Invoke(c);
            return _search.SearchAsync(c);
        }

        // ------------------------------------------------------------------ roles

        [TestMethod]
        public async Task MembersAndTrainers_CannotChangeFoods()
        {
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.CreateAsync(new FoodInput { CategoryId = _fruits, Name = "x" }, Member)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.CreateAsync(new FoodInput { CategoryId = _fruits, Name = "x" }, Trainer)).ErrorKind);
        }

        [TestMethod]
        public async Task FoodEditor_CreatesDraft_WithEnglishNameAndAudit()
        {
            var id = await NewFoodAsync("ZqTest Mango " + Key());

            var food = _db.Foods.Single(f => f.Id == id);
            Assert.AreEqual(FoodStatus.Draft, food.Status);
            Assert.AreEqual(Editor.UserId, food.CreatedByUserId);
            Assert.IsTrue(_db.FoodNames.Any(n => n.FoodId == id && n.LanguageId == _en && n.IsPrimary && n.Name == food.Name));
            var audit = _db.FoodAuditLog.Single(a => a.FoodId == id);
            Assert.AreEqual(FoodAuditAction.Created, audit.Action);
            Assert.AreEqual(Editor.UserId, audit.UserId);
        }

        [TestMethod]
        public async Task FoodEditor_CannotPublishArchiveOrVerify()
        {
            var id = await NewFoodAsync("ZqTest Guava " + Key());
            var profile = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m)), Admin1);

            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.PublishAsync(id, Editor)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.ArchiveAsync(id, Editor)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _profiles.VerifyAsync(profile.Value, null, null, Editor)).ErrorKind);
        }

        [TestMethod]
        public async Task DuplicateNames_GetUniqueSlugs()
        {
            var name = "ZqTest Duplicate " + Key();
            var a = await NewFoodAsync(name);
            var b = await NewFoodAsync(name);
            var slugs = _db.Foods.Where(f => f.Id == a || f.Id == b).Select(f => f.Slug).ToList();
            Assert.AreEqual(2, slugs.Distinct().Count());
            Assert.IsTrue(slugs.Any(s => s.EndsWith("-2")));
        }

        // ------------------------------------------------------------------ verification workflow

        [TestMethod]
        public async Task FoodEditor_CannotVerifyOwnEntry_DifferentAdminCan()
        {
            var id = await NewFoodAsync("ZqTest Papaya " + Key());
            var profile = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m), (_protein, 1m)), Editor);
            Ok(profile);

            var own = await _profiles.VerifyAsync(profile.Value, null, null, Editor);
            Assert.AreEqual(OperationErrorKind.Forbidden, own.ErrorKind);

            Ok(await _profiles.VerifyAsync(profile.Value, null, "Matches source.", Admin1));
            var saved = _db.NutritionProfiles.Single(p => p.Id == profile.Value);
            Assert.AreEqual(VerificationStatus.Verified, saved.VerificationStatus);
            Assert.AreEqual(Admin1.UserId, saved.VerifiedByUserId);
            Assert.IsTrue(saved.IsPrimary, "First verified profile becomes primary.");
        }

        [TestMethod]
        public async Task AdminWhoEnteredOrEdited_CannotVerify()
        {
            var id = await NewFoodAsync("ZqTest Fig " + Key(), Admin1);
            var profile = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m)), Admin1);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _profiles.VerifyAsync(profile.Value, null, null, Admin1)).ErrorKind, "Creator");

            // Admin2 edits it -> Admin2 is now a contributor too; nobody among {Admin1, Admin2} may verify.
            Ok(await _profiles.UpdateAsync(profile.Value, Profile(_ifct, (_energy, 11m)), null, Admin2));
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _profiles.VerifyAsync(profile.Value, null, null, Admin2)).ErrorKind, "Editor");
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _profiles.VerifyAsync(profile.Value, null, null, Admin1)).ErrorKind, "Creator still blocked");

            var third = new Actor("test-admin-3", "Test Admin Three", new[] { RoleNames.Admin });
            Ok(await _profiles.VerifyAsync(profile.Value, null, null, third));
        }

        [TestMethod]
        public async Task EditingVerifiedProfile_ResetsVerification_AndHistoryIsComplete()
        {
            var id = await NewFoodAsync("ZqTest Plum " + Key());
            var profile = (await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m)), Editor)).Value;
            Ok(await _profiles.VerifyAsync(profile, null, "ok", Admin1));
            Ok(await _profiles.UpdateAsync(profile, Profile(_ifct, (_energy, 12m), (_protein, 1m)), null, Editor));

            var saved = _db.NutritionProfiles.Single(p => p.Id == profile);
            Assert.AreEqual(VerificationStatus.Unverified, saved.VerificationStatus);
            Assert.IsNull(saved.VerifiedByUserId);

            Ok(await _profiles.VerifyAsync(profile, null, "re-checked", Admin2));
            var history = await _profiles.GetHistoryAsync(profile);
            CollectionAssert.AreEqual(
                new[] { NutritionProfileAction.Created, NutritionProfileAction.Verified, NutritionProfileAction.VerificationReset, NutritionProfileAction.Verified },
                history.Select(h => h.Action).ToArray());
            CollectionAssert.AreEqual(new[] { Editor.UserId, Admin1.UserId, Editor.UserId, Admin2.UserId }, history.Select(h => h.UserId).ToArray());
            Assert.AreEqual(VerificationStatus.Verified, history[1].StatusAfter);
            Assert.AreEqual(VerificationStatus.Unverified, history[2].StatusAfter);
        }

        [TestMethod]
        public async Task Reject_RequiresNote_AndRejectedMustBeEditedBeforeVerification()
        {
            var id = await NewFoodAsync("ZqTest Pear " + Key());
            var profile = (await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m)), Editor)).Value;

            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.RejectAsync(profile, null, " ", Admin1)).ErrorKind);
            Ok(await _profiles.RejectAsync(profile, null, "Energy differs from the table.", Admin1));
            Assert.AreEqual(OperationErrorKind.Conflict, (await _profiles.VerifyAsync(profile, null, null, Admin2)).ErrorKind);

            Ok(await _profiles.UpdateAsync(profile, Profile(_ifct, (_energy, 9m)), null, Editor));
            Ok(await _profiles.VerifyAsync(profile, null, null, Admin2));
        }

        [TestMethod]
        public async Task MissingValues_AreNotStored_AndInvalidInputIsRejected()
        {
            var id = await NewFoodAsync("ZqTest Kiwi " + Key());
            var created = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m), (_protein, null), (_iron, null)), Editor);
            Ok(created);
            Assert.AreEqual(1, _db.NutrientValues.Count(v => v.NutritionProfileId == created.Value), "Null = not available, no row.");

            var noReference = Profile(_ifct, (_energy, 1m));
            noReference.SourceReference = " ";
            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.CreateAsync(id, noReference, Editor)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.CreateAsync(id, Profile(-1, (_energy, 1m)), Editor)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.CreateAsync(id, Profile(_ifct, (_protein, -1m)), Editor)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.CreateAsync(id, Profile(_ifct, (_protein, 101m)), Editor)).ErrorKind);

            var otherFood = await NewFoodAsync("ZqTest Other " + Key());
            var variety = await _foods.AddVarietyAsync(otherFood, new FoodVarietyInput { Name = "V" }, Editor);
            var wrongVariety = Profile(_ifct, (_energy, 1m));
            wrongVariety.FoodVarietyId = variety.Value;
            Assert.AreEqual(OperationErrorKind.Validation, (await _profiles.CreateAsync(id, wrongVariety, Editor)).ErrorKind);
        }

        [TestMethod]
        public async Task VerificationQueue_FlagsWhoMayVerify()
        {
            var id = await NewFoodAsync("ZqTest Lime " + Key());
            var profile = (await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 10m)), Admin1)).Value;

            var forAdmin1 = (await _profiles.GetVerificationQueueAsync(Admin1)).Single(q => q.ProfileId == profile);
            var forAdmin2 = (await _profiles.GetVerificationQueueAsync(Admin2)).Single(q => q.ProfileId == profile);
            Assert.IsFalse(forAdmin1.CanVerify);
            Assert.IsTrue(forAdmin2.CanVerify);
            Assert.AreEqual(1, forAdmin2.ValueCount);
        }

        // ------------------------------------------------------------------ publishing & visibility

        [TestMethod]
        public async Task Publish_IsBlocked_UntilChecklistComplete()
        {
            var id = await NewFoodAsync("ZqTest Melon " + Key());
            var result = await _foods.PublishAsync(id, Admin1);
            Assert.AreEqual(OperationErrorKind.Validation, result.ErrorKind);
            Assert.IsTrue(result.Errors.Any(e => e.Contains("Verified primary nutrition profile")));
            Assert.IsTrue(result.Errors.Any(e => e.Contains("Telugu")));
            Assert.AreEqual(FoodStatus.Draft, _db.Foods.Single(f => f.Id == id).Status);
        }

        [TestMethod]
        public async Task UncitedHealthNote_BlocksPublishing_AndServiceRejectsNewUncitedNotes()
        {
            var food = await PublishedFoodAsync("ZqTest Cherry " + Key(), "చెర్రీ-" + Key(), "चेरी-" + Key(), null, _ifct, (_energy, 10m));
            Ok(await _foods.UnpublishAsync(food.Id, Admin1));
            var uncited = await _foods.AddHealthNoteAsync(food.Id, new HealthNoteInput { NoteType = HealthNoteType.Benefit, LanguageId = _en, Title = "T", Body = "B" }, Editor);
            Assert.AreEqual(OperationErrorKind.Validation, uncited.ErrorKind);

            // Legacy rows may predate the mandatory-source service rule; the publishing rule
            // remains a final guard for such stored content.
            _db.FoodHealthNotes.Add(new FoodHealthNote
            {
                FoodId = food.Id,
                LanguageId = _en,
                NoteType = HealthNoteType.Benefit,
                Title = "Legacy note",
                Body = "Legacy uncited text",
                CreatedByUserId = Editor.UserId,
                UpdatedByUserId = Editor.UserId
            });
            await _db.SaveChangesAsync();

            var result = await _foods.PublishAsync(food.Id, Admin1);
            Assert.IsTrue(result.Errors.Any(e => e.Contains("cites a source")), result.ToString());
        }

        [TestMethod]
        public async Task OnlyPublishedAndVerified_FoodsArePublic()
        {
            var key = Key();
            var food = await PublishedFoodAsync("ZqTest Visible " + key, "పరీక్ష-" + key, "परीक्षण-" + key, "pariksan" + key, _ifct, (_energy, 10m));
            Assert.IsTrue((await SearchAsync("ZqTest Visible " + key)).Items.Any(i => i.Id == food.Id));
            Assert.IsNotNull(await _search.GetPublicDetailsAsync(food.Slug));

            // Draft food with verified nutrition: not public.
            var draft = await NewFoodAsync("ZqTest Visible " + key + " draft");
            var draftProfile = (await _profiles.CreateAsync(draft, Profile(_ifct, (_energy, 1m)), Editor)).Value;
            Ok(await _profiles.VerifyAsync(draftProfile, null, null, Admin1));
            Assert.IsFalse((await SearchAsync("ZqTest Visible " + key)).Items.Any(i => i.Id == draft));

            // Published food whose primary profile is edited (verification cleared): disappears everywhere.
            Ok(await _profiles.UpdateAsync(food.ProfileId, Profile(_ifct, (_energy, 11m)), null, Editor));
            Assert.IsFalse((await SearchAsync("ZqTest Visible " + key)).Items.Any(i => i.Id == food.Id));
            Assert.IsNull(await _search.GetPublicDetailsAsync(food.Slug));

            // Re-verified by another Admin: visible again.
            Ok(await _profiles.VerifyAsync(food.ProfileId, null, null, Admin2));
            Assert.IsNotNull(await _search.GetPublicDetailsAsync(food.Slug));

            // Archived: gone.
            Ok(await _foods.ArchiveAsync(food.Id, Admin1));
            Assert.IsNull(await _search.GetPublicDetailsAsync(food.Slug));
        }

        [TestMethod]
        public async Task ImportPreflight_AcceptsConvertedEnergyMicronutrientsAndOneWordNames()
        {
            var drafts = TestFoodData.TenFoods().Foods;
            var oneWord = drafts[3];
            oneWord.EnglishName = "ZqTest" + Key(); // one word: the slug folds to the same key as the name
            oneWord.Nutrition.ValuesByNutrientCode.Remove("ENERGY"); // only the kJ value is left
            oneWord.Nutrition.ValuesByNutrientCode["VIT_C"] = 1.5m; // mg
            oneWord.Nutrition.ValuesByNutrientCode["FOLATE"] = 2.5m; // µg

            var report = await new FoodImportPreflightService(_db).RunAsync(drafts, TestFoodData.TenFoods().Sources);

            var nutrientIssues = report.Foods.SelectMany(f => f.Issues).Where(i => i.Code.StartsWith("NUTRIENT")).Select(i => i.Message);
            Assert.AreEqual(string.Empty, string.Join("; ", nutrientIssues));
            var item = report.Foods.Single(f => f.Key == oneWord.Key);
            Assert.IsFalse(item.Issues.Any(i => i.Code == "DUPLICATE_IMPORT"), "A food must not be reported as a duplicate of itself.");
            Assert.AreEqual(119.503m, item.Prepared.Nutrition.Values[_energy]); // 500 kJ / 4.184
        }

        /// <summary>Unique names: the test database may already hold manually entered foods such as "Apple".</summary>
        private static FoodImportDataset UniqueDataset(string suffix)
        {
            var dataset = TestFoodData.TenFoods();
            foreach (var draft in dataset.Foods)
            {
                draft.EnglishName += suffix;
                draft.ScientificName = draft.ScientificName == null ? null : draft.ScientificName + suffix;
                foreach (var name in draft.Names)
                {
                    name.Name += suffix;
                    name.Transliteration += suffix;
                }
            }

            return dataset;
        }

        /// <summary>The Food Assistant on the real services. Comparisons need several public foods; they are rolled back.</summary>
        [TestMethod]
        public async Task FoodAssistant_ComparesAndFindsAlternatives_OnlyAmongPublicFoods()
        {
            string key = Key(), a = "ZqTestLime" + key, b = "ZqTestPlum" + key, c = "ZqTestMelon tropical" + key, d = "ZqTestCherry" + key, e = "ZqTestKiwi" + key, draft = "ZqTestDraft" + key;
            var first = await Add(a, (_energy, 80m), (_protein, 1.5m));
            await Add(b, (_energy, 40m), (_protein, 2m), (_iron, 0.5m));
            await Add(c, (_protein, 9m)); // no energy value
            var archived = await Add(d, (_energy, 1m), (_protein, 50m));
            var changed = await Add(e, (_energy, 2m), (_protein, 60m));
            Ok(await _foods.ArchiveAsync(archived.Id, Admin1));
            _db.NutritionProfiles.Single(p => p.Id == changed.ProfileId).VerificationStatus = VerificationStatus.Unverified;
            await _db.SaveChangesAsync();
            await NewFoodAsync(draft);
            await NewFoodAsync("ZqTestSecret tropical" + key);

            var provider = new AiServicesTests.FakeProvider();
            var settings = AiServicesTests.Settings();
            var chat = new AiChatService(settings, provider, new AiConversationStore(TimeSpan.FromMinutes(5)), new AiRequestLimiter(settings), new FoodModule(_search, _compare, x => throw new InvalidOperationException("Records were read")));
            FoodAnswer shown = null;
            async Task<string> Ask(string text)
            {
                shown = null;
                var result = await chat.AskAsync(new AiQuestion { Text = text }, Admin1, x => Task.CompletedTask, CancellationToken.None, food => { shown = food; return Task.CompletedTask; });
                Assert.AreEqual(AiErrorKind.None, result.Error, text);
                return result.Notice;
            }

            var compared = await Ask("Compare the iron of " + a + " and " + b);
            StringAssert.Contains(compared, a + " has more calories per 100 g.");
            StringAssert.Contains(compared, b + " has more protein per 100 g.");
            StringAssert.Contains(compared, "fiber, sugars and iron.");
            Assert.IsNull(shown.Comparison.Rows.Single(r => r.Code == "IRON").First, "Missing must stay missing");
            Assert.AreEqual(0.5m, shown.Comparison.Rows.Single(r => r.Code == "IRON").Second);
            StringAssert.Contains(await Ask("Compare " + a + " and " + c), "a value is not available: calories");

            await Ask("What is a lower-calorie alternative to " + a + "?");
            CollectionAssert.AreEqual(new[] { b }, shown.List.Foods.Select(f => f.Name).ToArray());
            StringAssert.Contains(shown.List.Criteria, "1 food was left out");
            await Ask("Which foods have the most protein?");
            CollectionAssert.AreEqual(new[] { c, b, a }, shown.List.Foods.Select(f => f.Name).ToArray());

            foreach (var hidden in new[] { d, e, draft })
            {
                StringAssert.Contains(await Ask("Compare " + a + " and " + hidden), "Only " + a + " was found");
                Assert.AreEqual(FoodModule.NotFound, await Ask("How much protein does " + hidden + " have?"));
            }

            // A hidden food that shares a word with a public one: only the public one is offered.
            Assert.AreEqual(string.Empty, await Ask("Tell me about ZqTestSecret tropical" + key));
            Assert.AreEqual(c, shown.List.Foods.Single().Name);

            Assert.AreEqual(0, provider.Requests.Count);
            Assert.IsNull(await Ask("Tell me about " + a));
            Assert.IsTrue(shown.Food.References.Any(r => r.ShortName == "IFCT 2017") && shown.Food.Nutrition.SourceReferenceNumber == 1);
            StringAssert.Contains(provider.Requests.Single().Messages.Last().Content, "Protein: 1.5 g");

            Task<(int Id, string Slug, int ProfileId)> Add(string name, params (int nutrient, decimal? amount)[] values) => PublishedFoodAsync(name, "పరీక్ష-" + Key(), "परीक्षण-" + Key(), "zz" + Key(), _ifct, values);
        }

        [TestMethod]
        public async Task Import_OutsideATransaction_RollsBackOnFailure_AndCommitsOnSuccess()
        {
            var suffix = " " + Key();
            var createdSources = new List<string>();
            using (new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled))
            {
                try
                {
                    int sourcesBefore;
                    using (var db = new FitLife360DbContext())
                    {
                        sourcesBefore = await db.Sources.CountAsync();

                        // The last food repeats a variety, which FoodService refuses after nine foods were saved.
                        var broken = UniqueDataset(suffix);
                        broken.Foods.Last().Varieties.Add(new FoodImportVarietyDraft { Name = "Same" });
                        broken.Foods.Last().Varieties.Add(new FoodImportVarietyDraft { Name = "Same" });
                        var failed = await new FoodImportService(db).ImportAsync(broken, Admin1);
                        Assert.IsFalse(failed.Succeeded);
                        StringAssert.Contains(failed.ToString(), "Nothing was imported");
                    }

                    using (var db = new FitLife360DbContext())
                    {
                        Assert.AreEqual(0, await db.Foods.CountAsync(f => f.Name.EndsWith(suffix)), "A failed import must save nothing.");
                        Assert.AreEqual(sourcesBefore, await db.Sources.CountAsync());

                        var imported = await new FoodImportService(db).ImportAsync(UniqueDataset(suffix), Admin1);
                        Ok(imported);
                        createdSources.AddRange(imported.Value.CreatedSources);
                    }

                    using (var db = new FitLife360DbContext())
                    {
                        Assert.AreEqual(10, await db.Foods.CountAsync(f => f.Name.EndsWith(suffix)));
                    }
                }
                finally
                {
                    // Remove only the rows this test committed.
                    using (var db = new FitLife360DbContext())
                    {
                        const string foods = "(SELECT Id FROM dbo.Foods WHERE Name LIKE '%' + @p0)";
                        const string profiles = "(SELECT Id FROM dbo.NutritionProfiles WHERE FoodId IN " + foods + ")";
                        db.Database.ExecuteSqlCommand(
                            "DELETE FROM dbo.NutrientValues WHERE NutritionProfileId IN " + profiles +
                            "; DELETE FROM dbo.NutritionProfileHistory WHERE NutritionProfileId IN " + profiles +
                            "; DELETE FROM dbo.NutritionProfiles WHERE FoodId IN " + foods +
                            "; DELETE FROM dbo.FoodAuditLog WHERE FoodId IN " + foods +
                            "; DELETE FROM dbo.Foods WHERE Name LIKE '%' + @p0", suffix);
                        foreach (var source in createdSources)
                        {
                            db.Database.ExecuteSqlCommand("DELETE FROM dbo.Sources WHERE ShortName = @p0", source);
                        }
                    }
                }
            }
        }

        [TestMethod]
        public async Task Import_SavesUnverifiedDraftsOnce_AndOnlyForAdmins()
        {
            var suffix = " " + Key();
            var dataset = UniqueDataset(suffix);
            var slugs = dataset.Foods.Select(f => SlugGenerator.Generate(f.EnglishName)).ToList();

            var import = new FoodImportService(_db);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await import.ImportAsync(dataset, Editor)).ErrorKind);

            var preview = await import.PreviewAsync(dataset);
            Assert.AreEqual(0, preview.BlockedCount, preview.ToMarkdown());
            Assert.IsFalse(await _db.Foods.AnyAsync(f => slugs.Contains(f.Slug)), "Preview must not save.");

            var result = await import.ImportAsync(dataset, Admin1);
            Ok(result);
            Assert.AreEqual(10, result.Value.Imported.Count);

            var foods = await _db.Foods.Include(f => f.Names).Include(f => f.NutritionProfiles.Select(p => p.Values)).Include(f => f.HealthNotes)
                .Where(f => slugs.Contains(f.Slug)).ToListAsync();
            Assert.AreEqual(10, foods.Count);
            Assert.IsTrue(foods.All(f => f.Status == FoodStatus.Draft && f.Names.Count == 3));
            Assert.IsTrue(foods.All(f => f.NutritionProfiles.Single().VerificationStatus == VerificationStatus.Unverified && !f.NutritionProfiles.Single().IsPrimary));
            Assert.IsTrue(foods.All(f => f.HealthNotes.Any() && f.HealthNotes.All(n => n.VerificationStatus == VerificationStatus.Unverified)));
            var first = foods.Single(f => f.Name == "Example Food 1" + suffix).NutritionProfiles.Single();
            Assert.AreEqual(119.5m, first.Values.Single(v => v.NutrientId == _energy).Amount);
            Assert.AreEqual(0, (await SearchAsync("Example Food 1" + suffix)).TotalCount, "Drafts are not public.");

            var again = await import.ImportAsync(dataset, Admin1);
            Assert.AreEqual(OperationErrorKind.Validation, again.ErrorKind);
            Assert.AreEqual(10, await _db.Foods.CountAsync(f => slugs.Contains(f.Slug)), "A second import must not duplicate foods.");
        }

        [TestMethod]
        public async Task PublicCategories_UseTranslationsAndCountOnlyEligibleFoods()
        {
            var before = (await _search.GetPublicCategoriesAsync("en")).Single(c => c.Slug == "fruits").FoodCount;
            var key = Key();
            var food = await PublishedFoodAsync("ZqTest Category " + key, "పండు-" + key, "फल-" + key, null, _ifct, (_energy, 10m));
            var draftId = await NewFoodAsync("ZqTest Category draft " + key);
            var category = await _db.FoodCategories.SingleAsync(c => c.Id == _fruits);
            var translation = await _db.FoodCategoryTranslations
                .SingleOrDefaultAsync(t => t.FoodCategoryId == _fruits && t.LanguageId == _te);
            var translatedName = "పండ్ల వర్గం " + key;
            if (translation == null)
            {
                _db.FoodCategoryTranslations.Add(new FoodCategoryTranslation
                {
                    FoodCategoryId = _fruits,
                    LanguageId = _te,
                    Name = translatedName
                });
            }
            else
            {
                translation.Name = translatedName;
            }
            await _db.SaveChangesAsync();

            var categories = await _search.GetPublicCategoriesAsync("te");
            var fruit = categories.Single(c => c.Slug == "fruits");
            Assert.AreEqual(translatedName, fruit.Name);
            Assert.AreEqual(category.Name, fruit.EnglishName);
            Assert.AreEqual(before + 1, fruit.FoodCount, "Draft foods must not appear in public category counts.");
            Assert.IsTrue(fruit.ImagePath.Contains(food.Slug) || fruit.ImagePath.StartsWith("Uploads/foods/fruits/"),
                "Category art is sourced only from an eligible food image.");

            var publicCategory = await _search.GetPublicCategoryAsync("FRUITS", "te");
            Assert.AreEqual(fruit.Name, publicCategory.Name);
            Assert.IsNull(await _search.GetPublicCategoryAsync("missing-category", "en"));

            var options = await _search.GetComparisonOptionsAsync();
            Assert.IsTrue(options.Any(option => option.Slug == food.Slug));
            Assert.IsFalse(options.Any(option => option.Name == "ZqTest Category draft " + key));
            Assert.IsTrue(_db.Foods.Any(f => f.Id == draftId));
        }

        [TestMethod]
        public async Task Details_ShowOnlyVerifiedCitedNotes_WithReferenceNumbers_AndMissingNutrientsAsNull()
        {
            var key = Key();
            var food = await PublishedFoodAsync("ZqTest Notes " + key, "నోట్స్-" + key, "नोट्स-" + key, null, _ifct, (_energy, 10m));

            var verified = await _foods.AddHealthNoteAsync(food.Id, new HealthNoteInput { NoteType = HealthNoteType.Benefit, LanguageId = _en, Title = "Verified benefit", Body = "Body", SourceId = _usda }, Editor);
            await _foods.AddHealthNoteAsync(food.Id, new HealthNoteInput { NoteType = HealthNoteType.Precaution, LanguageId = _en, Title = "Unverified precaution", Body = "Body", SourceId = _ifct }, Editor);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.VerifyHealthNoteAsync(verified.Value, Editor)).ErrorKind);
            Ok(await _foods.VerifyHealthNoteAsync(verified.Value, Admin2));

            var details = await _search.GetPublicDetailsAsync(food.Slug);
            Assert.AreEqual(1, details.Benefits.Count);
            Assert.AreEqual(0, details.Precautions.Count, "Unverified notes are hidden.");
            Assert.AreEqual(1, details.Nutrition.SourceReferenceNumber, "Nutrition source is reference [1].");
            Assert.AreEqual(2, details.Benefits[0].ReferenceNumber, "USDA cited by the note is reference [2].");
            Assert.AreEqual(10m, details.Nutrition.Nutrients.Single(n => n.Code == "ENERGY").Amount);
            Assert.IsNull(details.Nutrition.Nutrients.Single(n => n.Code == "PROTEIN").Amount, "Missing value stays null.");
            Assert.AreEqual(_db.Nutrients.Count(n => n.IsActive), details.Nutrition.Nutrients.Count);
        }

        // ------------------------------------------------------------------ search

        [TestMethod]
        public async Task Search_FindsByEnglishTeluguHindiAndTransliteration()
        {
            var key = Key();
            var food = await PublishedFoodAsync("ZqTest Banana " + key, "అరటిపండు" + key, "केला" + key, "kela" + key, _ifct, (_energy, 10m));

            Assert.AreEqual("English name", (await SearchAsync("zqtest banana " + key)).Items.Single(i => i.Id == food.Id).MatchedOn);
            Assert.AreEqual("Telugu name", (await SearchAsync("అరటిపండు" + key)).Items.Single(i => i.Id == food.Id).MatchedOn);
            Assert.AreEqual("Hindi name", (await SearchAsync("केला" + key)).Items.Single(i => i.Id == food.Id).MatchedOn);
            Assert.AreEqual("Hindi transliteration", (await SearchAsync("Kelā" + key)).Items.Single(i => i.Id == food.Id).MatchedOn);

            var item = (await SearchAsync("kela" + key)).Items.Single(i => i.Id == food.Id);
            Assert.AreEqual("అరటిపండు" + key, item.TeluguName);
            Assert.AreEqual("केला" + key, item.HindiName);
            Assert.AreEqual("fruits", item.CategorySlug);
        }

        [TestMethod]
        public async Task Search_FiltersByCategory()
        {
            var key = Key();
            var fruit = await PublishedFoodAsync("ZqTest Cat " + key + " fruit", "ఫ" + key, "फ" + key, null, _ifct, (_energy, 10m));
            var result = await SearchAsync("ZqTest Cat " + key, c => c.CategorySlug = "vegetables");
            Assert.IsFalse(result.Items.Any(i => i.Id == fruit.Id));
            result = await SearchAsync("ZqTest Cat " + key, c => c.CategorySlug = "fruits");
            Assert.IsTrue(result.Items.Any(i => i.Id == fruit.Id));
        }

        [TestMethod]
        public async Task NutrientFilters_ExcludeFoodsWithMissingValues_NeverTreatedAsZero()
        {
            var key = Key();
            var withProtein = await PublishedFoodAsync("ZqTest Filter " + key + " A", "ఏ" + key, "ए" + key, null, _ifct, (_energy, 50m), (_protein, 8m));
            var noProtein = await PublishedFoodAsync("ZqTest Filter " + key + " B", "బి" + key, "बी" + key, null, _ifct, (_energy, 300m));

            var minZero = await SearchAsync("ZqTest Filter " + key, c => c.MinProtein = 0);
            Assert.IsTrue(minZero.Items.Any(i => i.Id == withProtein.Id));
            Assert.IsFalse(minZero.Items.Any(i => i.Id == noProtein.Id), "Missing protein must not match 'protein >= 0'.");

            var maxTen = await SearchAsync("ZqTest Filter " + key, c => c.MaxProtein = 10);
            Assert.IsFalse(maxTen.Items.Any(i => i.Id == noProtein.Id), "Missing protein must not match 'protein <= 10'.");

            var lowCalorie = await SearchAsync("ZqTest Filter " + key, c => { c.MinCalories = 0; c.MaxCalories = 100; });
            CollectionAssert.AreEqual(new[] { withProtein.Id }, lowCalorie.Items.Select(i => i.Id).ToArray());

            var byProtein = await SearchAsync("ZqTest Filter " + key, c => c.Sort = FoodSearchSort.ProteinDescending);
            Assert.AreEqual(noProtein.Id, byProtein.Items.Last().Id, "Foods without protein sort last.");
            Assert.IsNull(byProtein.Items.Last().Protein);
        }

        // ------------------------------------------------------------------ comparison

        [TestMethod]
        public async Task Compare_MarksHigherValues_AndNeverComparesMissing()
        {
            var key = Key();
            var a = await PublishedFoodAsync("ZqTest Cmp " + key + " A", "ఎ" + key, "अ" + key, null, _ifct, (_energy, 50m), (_protein, 8m), (_iron, 1m));
            var b = await PublishedFoodAsync("ZqTest Cmp " + key + " B", "బ" + key, "ब" + key, null, _usda, (_energy, 60m), (_protein, 8m));

            var result = await _compare.CompareAsync(a.Slug, b.Slug);
            Ok(result);
            var rows = result.Value.Rows.ToDictionary(r => r.Code);
            Assert.AreEqual(ComparisonWinner.Second, rows["ENERGY"].Higher);
            Assert.AreEqual(ComparisonWinner.Equal, rows["PROTEIN"].Higher);
            Assert.AreEqual(ComparisonWinner.None, rows["IRON"].Higher, "Iron missing for B: no winner.");
            Assert.IsNull(rows["IRON"].Second);
            Assert.IsTrue(result.Value.SourcesDiffer, "IFCT vs USDA must be flagged.");
        }

        [TestMethod]
        public async Task Compare_RejectsSameFood_AndNonPublicFoods()
        {
            var key = Key();
            var a = await PublishedFoodAsync("ZqTest Cmp2 " + key, "ఒ" + key, "ओ" + key, null, _ifct, (_energy, 50m));
            var draft = await NewFoodAsync("ZqTest Cmp2 draft " + key);
            var draftSlug = _db.Foods.Where(f => f.Id == draft).Select(f => f.Slug).Single();

            Assert.AreEqual(OperationErrorKind.Validation, (await _compare.CompareAsync(a.Slug, a.Slug)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.NotFound, (await _compare.CompareAsync(a.Slug, draftSlug)).ErrorKind);
        }

        // ------------------------------------------------------------------ archive, concurrency, audit

        [TestMethod]
        public async Task ArchivedFood_CannotBeEdited_UntilRestored()
        {
            var id = await NewFoodAsync("ZqTest Archive " + Key());
            Ok(await _foods.ArchiveAsync(id, Admin1));
            var edit = await _foods.UpdateAsync(id, new FoodInput { CategoryId = _fruits, Name = "Changed" }, null, Editor);
            Assert.AreEqual(OperationErrorKind.Conflict, edit.ErrorKind);

            Ok(await _foods.RestoreAsync(id, Admin1));
            Assert.AreEqual(FoodStatus.Draft, _db.Foods.Single(f => f.Id == id).Status);
            Ok(await _foods.UpdateAsync(id, new FoodInput { CategoryId = _vegetables, Name = "ZqTest Archive changed" }, null, Editor));

            var actions = _db.FoodAuditLog.Where(a => a.FoodId == id).OrderBy(a => a.Id).Select(a => a.Action).ToArray();
            CollectionAssert.AreEqual(new[] { FoodAuditAction.Created, FoodAuditAction.Archived, FoodAuditAction.Restored, FoodAuditAction.Updated }, actions);
        }

        [TestMethod]
        public async Task StaleRowVersion_IsReportedAsConflict()
        {
            var id = await NewFoodAsync("ZqTest Stale " + Key());
            var original = _db.Foods.AsNoTracking().Single(f => f.Id == id).RowVersion;

            // First editor saves with the version they loaded: succeeds and changes the row version.
            Ok(await _foods.UpdateAsync(id, new FoodInput { CategoryId = _fruits, Name = "ZqTest Stale first", Description = "d" }, original, Admin1));

            // Second editor submits a form rendered with the ORIGINAL version: must be refused, not overwrite.
            var stale = await _foods.UpdateAsync(id, new FoodInput { CategoryId = _fruits, Name = "ZqTest Stale second", Description = "d" }, original, Editor);
            Assert.AreEqual(OperationErrorKind.Conflict, stale.ErrorKind);
        }

        [TestMethod]
        public async Task EnglishPrimaryName_IsProtected_AndStaysInSyncWithFoodName()
        {
            var id = await NewFoodAsync("ZqTest Sync " + Key());
            var english = _db.FoodNames.Single(n => n.FoodId == id && n.LanguageId == _en);

            Assert.AreEqual(OperationErrorKind.Validation, (await _foods.RemoveNameAsync(english.Id, Editor)).ErrorKind);
            Ok(await _foods.UpdateAsync(id, new FoodInput { CategoryId = _fruits, Name = "ZqTest Sync renamed" }, null, Editor));
            Assert.AreEqual("ZqTest Sync renamed", _db.FoodNames.Single(n => n.Id == english.Id).Name);
        }

        [TestMethod]
        public async Task StaleNameRowVersion_IsReportedAsConflict()
        {
            var id = await NewFoodAsync("ZqTest NameStale " + Key());
            var name = await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _hi, Name = "ZqName", IsPrimary = true }, Editor);
            Ok(name);

            var original = _db.FoodNames.AsNoTracking().Single(n => n.Id == name.Value).RowVersion;
            Assert.IsNotNull(original, "FoodNames.RowVersion should be populated by SQL Server.");

            Ok(await _foods.UpdateNameAsync(name.Value, new FoodNameInput { LanguageId = _hi, Name = "ZqName first", IsPrimary = true }, Editor, original));

            var stale = await _foods.UpdateNameAsync(name.Value, new FoodNameInput { LanguageId = _hi, Name = "ZqName second", IsPrimary = true }, Editor, original);
            Assert.AreEqual(OperationErrorKind.Conflict, stale.ErrorKind);
            Assert.AreEqual(ServiceBase.ConcurrencyMessage, stale.Errors.Single());
            Assert.AreEqual("ZqName first", _db.FoodNames.AsNoTracking().Single(n => n.Id == name.Value).Name);
        }

        [TestMethod]
        public async Task NullOrTamperedNameRowVersion_BehavesAsExpected()
        {
            var id = await NewFoodAsync("ZqTest NameNull " + Key());
            var name = await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _hi, Name = "ZqName", IsPrimary = true }, Editor);
            Ok(name);

            // No token (back-compatible call shape): checked nothing, still succeeds.
            Ok(await _foods.UpdateNameAsync(name.Value, new FoodNameInput { LanguageId = _hi, Name = "ZqName null", IsPrimary = true }, Editor));

            // Tampered token never matches a real row version.
            var tampered = await _foods.UpdateNameAsync(name.Value, new FoodNameInput { LanguageId = _hi, Name = "ZqName tampered", IsPrimary = true }, Editor, new byte[8]);
            Assert.AreEqual(OperationErrorKind.Conflict, tampered.ErrorKind);
            Assert.AreEqual("ZqName null", _db.FoodNames.AsNoTracking().Single(n => n.Id == name.Value).Name);
        }

        [TestMethod]
        public async Task StaleVarietyRowVersion_IsReportedAsConflict()
        {
            var id = await NewFoodAsync("ZqTest VarietyStale " + Key());
            var variety = await _foods.AddVarietyAsync(id, new FoodVarietyInput { Name = "ZqVariety", SortOrder = 1 }, Editor);
            Ok(variety);

            var original = _db.FoodVarieties.AsNoTracking().Single(v => v.Id == variety.Value).RowVersion;
            Assert.IsNotNull(original, "FoodVarieties.RowVersion should be populated by SQL Server.");

            Ok(await _foods.UpdateVarietyAsync(variety.Value, new FoodVarietyInput { Name = "ZqVariety first", SortOrder = 1 }, Editor, original));

            var stale = await _foods.UpdateVarietyAsync(variety.Value, new FoodVarietyInput { Name = "ZqVariety second", SortOrder = 1 }, Editor, original);
            Assert.AreEqual(OperationErrorKind.Conflict, stale.ErrorKind);
            Assert.AreEqual("ZqVariety first", _db.FoodVarieties.AsNoTracking().Single(v => v.Id == variety.Value).Name);
        }

        [TestMethod]
        public async Task NameEdit_StillInvalidatesAnOpenOverviewForm()
        {
            var id = await NewFoodAsync("ZqTest CrossTab " + Key());
            var foodVersion = _db.Foods.AsNoTracking().Single(f => f.Id == id).RowVersion;

            var name = await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _hi, Name = "ZqCross", IsPrimary = true }, Editor);
            Ok(name);

            // Touch() bumped Foods.RowVersion, so an Overview form opened earlier must conflict.
            var stale = await _foods.UpdateAsync(id, new FoodInput { CategoryId = _fruits, Name = "ZqTest CrossTab changed" }, foodVersion, Editor);
            Assert.AreEqual(OperationErrorKind.Conflict, stale.ErrorKind);
        }

        [TestMethod]
        public void ChildRowVersionColumns_AreEightByteTimestamps()
        {
            var rows = _db.Database.SqlQuery<string>(
                "SELECT t.name + '.' + c.name + ':' + ty.name + ':' + CONVERT(varchar(10), c.max_length) " +
                "FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id " +
                "WHERE c.name = 'RowVersion' AND t.name IN ('FoodNames', 'FoodVarieties', 'FoodImages')").ToList();

            CollectionAssert.AreEquivalent(
                new[] { "FoodNames.RowVersion:timestamp:8", "FoodVarieties.RowVersion:timestamp:8", "FoodImages.RowVersion:timestamp:8" },
                rows);
        }

        // ------------------------------------------------------------------ nutrition profiles (Step 5)

        [TestMethod]
        public async Task ProfileList_ReturnsPrimaryFirst_WithValueCounts()
        {
            var id = await NewFoodAsync("ZqTest NutList " + Key());
            Ok(await _profiles.CreateAsync(id, Profile(_ifct), Editor));
            var usda = await _profiles.CreateAsync(id, Profile(_usda, (_energy, 52m), (_protein, 0.3m)), Editor);
            Ok(usda);
            Ok(await _profiles.VerifyAsync(usda.Value, null, "Checked.", Admin1));

            var rows = await _profiles.GetProfilesForFoodAsync(id);

            Assert.AreEqual(2, rows.Count);
            Assert.IsTrue(rows[0].IsPrimary, "The verified primary profile is listed first.");
            Assert.AreEqual("USDA FDC", rows[0].SourceShortName);
            Assert.AreEqual(2, rows[0].ValueCount);
            Assert.AreEqual("IFCT 2017", rows[1].SourceShortName);
            Assert.AreEqual(0, rows[1].ValueCount);
        }

        [TestMethod]
        public async Task ProfileForEdit_ListsAllTwentySevenNutrients_AndKeepsMissingOnesEmpty()
        {
            var id = await NewFoodAsync("ZqTest NutEdit " + Key());
            var created = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 52m), (_iron, 0.26m)), Editor);
            Ok(created);

            var edit = await _profiles.GetForEditAsync(created.Value);

            Assert.IsNotNull(edit);
            Assert.AreEqual(27, edit.Nutrients.Count, "The approved catalogue has 27 nutrients.");
            Assert.AreEqual(6, edit.Nutrients.Count(n => n.Group == NutrientGroup.EnergyAndMacronutrients));
            Assert.AreEqual(11, edit.Nutrients.Count(n => n.Group == NutrientGroup.Vitamin));
            Assert.AreEqual(10, edit.Nutrients.Count(n => n.Group == NutrientGroup.Mineral));

            // Values that were entered come back; the rest stay null ("not available"), never 0.
            Assert.AreEqual(52m, edit.Nutrients.Single(n => n.Code == "ENERGY").Amount);
            Assert.AreEqual(0.26m, edit.Nutrients.Single(n => n.Code == "IRON").Amount);
            Assert.IsNull(edit.Nutrients.Single(n => n.Code == "PROTEIN").Amount);
            Assert.AreEqual(2, edit.ValueCount);
        }

        [TestMethod]
        public async Task ProfileForEdit_MissingProfile_ReturnsNull()
        {
            Assert.IsNull(await _profiles.GetForEditAsync(-12345));
        }

        [TestMethod]
        public async Task VerifiedProfile_EditClearsVerification_AndKeepsHistory()
        {
            var id = await NewFoodAsync("ZqTest NutReset " + Key());
            var created = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 52m)), Editor);
            Ok(created);
            Ok(await _profiles.VerifyAsync(created.Value, null, "Checked.", Admin1));

            var edit = await _profiles.GetForEditAsync(created.Value);
            Ok(await _profiles.UpdateAsync(created.Value, Profile(_ifct, (_energy, 53m)), edit.RowVersion, Editor));

            var after = await _profiles.GetForEditAsync(created.Value);
            Assert.AreEqual(VerificationStatus.Unverified, after.VerificationStatus);

            // The profile keeps its primary flag, but it is no longer verified, so the food leaves
            // the public pages (PublicFoodQueries requires primary AND verified).
            Assert.IsTrue(after.IsPrimary, "Editing does not change which profile is primary.");
            Assert.AreEqual(VerificationStatus.Unverified, _db.NutritionProfiles.Single(p => p.Id == created.Value).VerificationStatus);

            var history = await _profiles.GetHistoryAsync(created.Value);
            CollectionAssert.Contains(history.Select(h => h.Action).ToList(), NutritionProfileAction.VerificationReset);
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == id && a.Action == FoodAuditAction.NutritionProfileUpdated));
        }

        [TestMethod]
        public async Task ProfileEdit_LeavesUnenteredNutrientsEmpty_RatherThanZero()
        {
            var id = await NewFoodAsync("ZqTest NutEmpty " + Key());
            var created = await _profiles.CreateAsync(id, Profile(_ifct, (_energy, 52m), (_protein, 0.3m)), Editor);
            Ok(created);

            var edit = await _profiles.GetForEditAsync(created.Value);
            // Re-save with only energy: protein must be removed, not stored as zero.
            Ok(await _profiles.UpdateAsync(created.Value, Profile(_ifct, (_energy, 52m)), edit.RowVersion, Editor));

            var after = await _profiles.GetForEditAsync(created.Value);
            Assert.AreEqual(1, after.ValueCount);
            Assert.IsNull(after.Nutrients.Single(n => n.Code == "PROTEIN").Amount);
            Assert.AreEqual(0, _db.NutrientValues.Count(v => v.NutritionProfileId == created.Value && v.Amount == 0m));
        }

        // ------------------------------------------------------------------ sources & categories

        [TestMethod]
        public async Task CitedSource_CannotBeDeleted_AndOnlyAdminsDelete()
        {
            var sources = new SourceService(_db);
            var created = await sources.CreateAsync(new SourceInput { ShortName = "ZqSrc " + Key(), Title = "Test source", SourceType = SourceType.Other, Priority = 50 }, Editor);
            Ok(created);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await sources.DeleteAsync(created.Value, Editor)).ErrorKind);

            var id = await NewFoodAsync("ZqTest Src " + Key());
            Ok(await _profiles.CreateAsync(id, Profile(created.Value, (_energy, 1m)), Editor));
            Assert.AreEqual(OperationErrorKind.Conflict, (await sources.DeleteAsync(created.Value, Admin1)).ErrorKind);

            var unused = await sources.CreateAsync(new SourceInput { ShortName = "ZqSrc " + Key(), Title = "Unused", SourceType = SourceType.Other, Priority = 50 }, Admin1);
            Ok(await sources.DeleteAsync(unused.Value, Admin1));
        }

        [TestMethod]
        public async Task Categories_AreAdminOnly_WithFixedSlugAndFolder()
        {
            var categories = new CategoryService(_db);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await categories.CreateAsync(new CategoryInput { Name = "x" }, Editor)).ErrorKind);

            var name = "ZqCat " + Key();
            var created = await categories.CreateAsync(new CategoryInput { Name = name }, Admin1);
            Ok(created);
            var cat = _db.FoodCategories.Single(c => c.Id == created.Value);
            var slug = cat.Slug;
            Ok(await categories.UpdateAsync(created.Value, new CategoryInput { Name = name + " renamed", Slug = "ignored", ImageFolder = "ignored" }, Admin1));
            _db.Entry(cat).Reload();
            Assert.AreEqual(slug, cat.Slug);
            Assert.AreEqual(slug, cat.ImageFolder);

            Ok(await categories.SetTranslationAsync(created.Value, _te, "వర్గం", Admin1));
            Assert.AreEqual("వర్గం", _db.FoodCategoryTranslations.Single(t => t.FoodCategoryId == created.Value && t.LanguageId == _te).Name);
        }

        [TestMethod]
        public async Task RemovingNamesAndReferences_IsAudited_WithTheirText()
        {
            var id = await NewFoodAsync("ZqTest Remove " + Key());
            var name = await _foods.AddNameAsync(id, new FoodNameInput { LanguageId = _hi, Name = "ZqHindi", IsPrimary = true }, Editor);
            Ok(name);
            Ok(await _foods.AddReferenceAsync(id, _ifct, null, Editor));

            Ok(await _foods.RemoveNameAsync(name.Value, Editor));
            Ok(await _foods.RemoveReferenceAsync(id, _ifct, Editor));

            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == id && a.Action == FoodAuditAction.NameRemoved && a.Details == "Hindi: ZqHindi"));
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == id && a.Action == FoodAuditAction.ReferenceRemoved && a.Details == "IFCT 2017"));
        }

        private HealthNoteInput NoteInput(HealthNoteType type = HealthNoteType.Benefit, int? sourceId = null, string title = null)
        {
            return new HealthNoteInput
            {
                NoteType = type,
                LanguageId = _en,
                Title = title ?? "Evidence note " + Key(),
                Body = "Information recorded from the cited test source.",
                SourceId = sourceId ?? _ifct,
                SourceDetail = "Table TEST",
                SortOrder = 1
            };
        }

        [TestMethod]
        public async Task HealthNoteRequiresActiveSource_AndContentEditorPermission()
        {
            var id = await NewFoodAsync("ZqTest Note source " + Key());
            Assert.AreEqual(OperationErrorKind.Forbidden,
                (await _foods.AddHealthNoteAsync(id, NoteInput(), Member)).ErrorKind);
            var uncited = NoteInput();
            uncited.SourceId = null;
            Assert.AreEqual(OperationErrorKind.Validation,
                (await _foods.AddHealthNoteAsync(id, uncited, Editor)).ErrorKind);

            var source = _db.Sources.Single(s => s.Id == _ifct);
            source.IsActive = false;
            await _db.SaveChangesAsync();
            Assert.AreEqual(OperationErrorKind.Validation,
                (await _foods.AddHealthNoteAsync(id, NoteInput(sourceId: _ifct), Editor)).ErrorKind);
        }

        [TestMethod]
        public async Task HealthNoteSupportsAllEvidenceBackedTypes()
        {
            var id = await NewFoodAsync("ZqTest Note types " + Key());
            foreach (var type in new[] { HealthNoteType.Benefit, HealthNoteType.Precaution, HealthNoteType.ProteinInformation })
            {
                var created = await _foods.AddHealthNoteAsync(id, NoteInput(type), Editor);
                Ok(created);
                Assert.AreEqual(type, _db.FoodHealthNotes.Single(n => n.Id == created.Value).NoteType);
            }
        }

        [TestMethod]
        public async Task HealthNoteVerificationBlocksEveryHistoricalEditorForThatFood()
        {
            var id = await NewFoodAsync("ZqTest Note contributors " + Key());
            var created = await _foods.AddHealthNoteAsync(id, NoteInput(), Editor);
            Ok(created);
            var noteId = created.Value;

            // Admin1 is no longer CreatedByUserId or UpdatedByUserId after Editor edits again.
            Ok(await _foods.UpdateHealthNoteAsync(noteId, NoteInput(title: "Edited by admin"), Admin1));
            Ok(await _foods.UpdateHealthNoteAsync(noteId, NoteInput(title: "Edited again"), Editor));
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _foods.VerifyHealthNoteAsync(noteId, Admin1)).ErrorKind);
            Ok(await _foods.VerifyHealthNoteAsync(noteId, Admin2));
            Assert.AreEqual(VerificationStatus.Verified, _db.FoodHealthNotes.Single(n => n.Id == noteId).VerificationStatus);
        }

        [TestMethod]
        public async Task RejectHealthNoteRequiresReason_AndStoresReviewDetailsInAuditHistory()
        {
            var id = await NewFoodAsync("ZqTest Note rejection " + Key());
            var created = await _foods.AddHealthNoteAsync(id, NoteInput(HealthNoteType.Precaution), Editor);
            Ok(created);
            Assert.AreEqual(OperationErrorKind.Validation, (await _foods.RejectHealthNoteAsync(created.Value, "  ", Admin1)).ErrorKind);

            var reason = "The cited table does not support this statement.";
            var before = DateTime.UtcNow;
            Ok(await _foods.RejectHealthNoteAsync(created.Value, reason, Admin1));
            var audit = _db.FoodAuditLog.Single(a => a.FoodId == id && a.Action == FoodAuditAction.HealthNoteRejected);
            Assert.AreEqual(Admin1.UserId, audit.UserId);
            Assert.IsTrue(audit.OccurredAtUtc >= before);
            StringAssert.Contains(audit.Details, "health-note:" + created.Value + "|reason:" + reason);

            var editor = await _foods.GetEditorAsync(id);
            var history = editor.HealthNotes.Single(n => n.Id == created.Value).Rejections.Single();
            Assert.AreEqual(created.Value, history.HealthNoteId);
            Assert.AreEqual(Admin1.DisplayName, history.UserDisplayName);
            Assert.AreEqual(reason, history.Reason);
        }

        [TestMethod]
        public async Task EditingVerifiedHealthNoteResetsVerification_AndRecordsAudit()
        {
            var id = await NewFoodAsync("ZqTest Note reset " + Key());
            var created = await _foods.AddHealthNoteAsync(id, NoteInput(), Editor);
            Ok(created);
            Ok(await _foods.VerifyHealthNoteAsync(created.Value, Admin1));

            Ok(await _foods.UpdateHealthNoteAsync(created.Value, NoteInput(title: "Revised evidence note"), Editor));
            var note = _db.FoodHealthNotes.Single(n => n.Id == created.Value);
            Assert.AreEqual(VerificationStatus.Unverified, note.VerificationStatus);
            Assert.IsNull(note.VerifiedByUserId);
            Assert.IsNull(note.VerifiedAtUtc);
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == id && a.Action == FoodAuditAction.HealthNoteUpdated && a.UserId == Editor.UserId));
        }

        [TestMethod]
        public async Task ReferencesUsedByNotesOrProfiles_CannotBeRemoved()
        {
            var id = await NewFoodAsync("ZqTest Reference protect " + Key());
            Ok(await _foods.AddReferenceAsync(id, _ifct, "Food reference", Editor));
            var note = await _foods.AddHealthNoteAsync(id, NoteInput(sourceId: _ifct), Editor);
            Ok(note);
            var blocked = await _foods.RemoveReferenceAsync(id, _ifct, Editor);
            Assert.AreEqual(OperationErrorKind.Conflict, blocked.ErrorKind);
            StringAssert.Contains(string.Join(" ", blocked.Errors), "health note");

            var other = await NewFoodAsync("ZqTest Reference profile " + Key());
            Ok(await _foods.AddReferenceAsync(other, _ifct, null, Editor));
            Ok(await _profiles.CreateAsync(other, Profile(_ifct, (_energy, 20m)), Editor));
            Assert.AreEqual(OperationErrorKind.Conflict, (await _foods.RemoveReferenceAsync(other, _ifct, Editor)).ErrorKind);
        }

        [TestMethod]
        public async Task PublishedFoodCannotLoseItsLastReference()
        {
            var id = await NewFoodAsync("ZqTest Last reference " + Key());
            var extraSource = await new SourceService(_db).CreateAsync(new SourceInput
            {
                ShortName = "ZqSrc " + Key(),
                Title = "Test-only source",
                SourceType = SourceType.Other,
                Priority = 90
            }, Editor);
            Ok(extraSource);

            Ok(await _foods.AddReferenceAsync(id, _ifct, null, Editor));
            Ok(await _foods.AddReferenceAsync(id, extraSource.Value, null, Editor));
            var food = _db.Foods.Single(f => f.Id == id);
            food.Status = FoodStatus.Published;
            await _db.SaveChangesAsync();

            Ok(await _foods.RemoveReferenceAsync(id, _ifct, Editor));
            var blocked = await _foods.RemoveReferenceAsync(id, extraSource.Value, Editor);
            Assert.AreEqual(OperationErrorKind.Conflict, blocked.ErrorKind);
            StringAssert.Contains(string.Join(" ", blocked.Errors), "at least one reference");
        }
    }
}
