using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.Entity.Migrations;
using System.Data.Entity.Validation;
using System.Data.SqlClient;
using System.Linq;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Entities.Foods;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Data;
using FitLife360.Data.Migrations;
using FitLife360.Data.Seed;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Data
{
    /// <summary>
    /// Runs against the development SQL Server database (FitLife360Connection in App.config).
    /// Every test works inside a TransactionScope that is never completed, so all changes roll back.
    /// Amounts used here are arbitrary TEST numbers on a throw-away test food, never real nutrition data.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public class FoodSchemaIntegrationTests
    {
        private TransactionScope _scope;
        private FitLife360DbContext _db;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open(); // one connection for the whole test: no DTC escalation
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose(); // not completed -> rolled back
        }

        // ---------- helpers ----------

        private Food NewTestFood(string suffix = null)
        {
            var key = (suffix ?? Guid.NewGuid().ToString("N").Substring(0, 8)).ToLowerInvariant();
            return new Food
            {
                FoodCategoryId = _db.FoodCategories.Single(c => c.Slug == "fruits").Id,
                Name = "Integration Test Food " + key,
                Slug = "integration-test-food-" + key,
                Status = FoodStatus.Draft,
                CreatedByUserId = "test-user"
            };
        }

        private NutritionProfile NewProfile(Food food)
        {
            return new NutritionProfile
            {
                Food = food,
                SourceId = _db.Sources.Single(s => s.ShortName == "IFCT 2017").Id,
                SourceReference = "TEST-REF",
                CreatedByUserId = "test-user"
            };
        }

        private static void AssertThrows<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }

            Assert.Fail("Expected " + typeof(T).Name);
        }

        // ---------- migration / lookup data ----------

        [TestMethod]
        public void Database_HasNoPendingMigrations_AndMatchesModel()
        {
            // DbMigrator opens its own connection: keep it outside the test transaction (read-only).
            using (new TransactionScope(TransactionScopeOption.Suppress))
            {
                var migrator = new DbMigrator(new Configuration());
                Assert.AreEqual(0, migrator.GetPendingMigrations().Count(), "Pending migrations exist.");
                Assert.IsTrue(migrator.GetDatabaseMigrations().Any(m => m.EndsWith("_AddFoodEncyclopedia")));
            }

            Assert.IsTrue(_db.Database.CompatibleWithModel(throwIfNoMetadata: true), "Model differs from the last migration.");
        }

        [TestMethod]
        public void LookupData_IsSeeded()
        {
            CollectionAssert.AreEquivalent(
                LookupData.Categories.Select(c => c.ImageFolder).ToArray(),
                _db.FoodCategories.Select(c => c.ImageFolder).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "en", "te", "hi" }, _db.Languages.Select(l => l.Code).ToArray());
            Assert.AreEqual(LookupData.Nutrients.Count, _db.Nutrients.Count(n => n.Code != null));
            Assert.AreEqual(1, _db.Sources.Single(s => s.ShortName == "IFCT 2017").Priority);
            Assert.AreEqual(2, _db.Sources.Single(s => s.ShortName == "USDA FDC").Priority);
            Assert.IsTrue(_db.Roles.Any(r => r.Name == RoleNames.FoodEditor), "FoodEditor role missing.");
        }

        [TestMethod]
        public void Seeder_IsIdempotent()
        {
            var before = new[] { _db.FoodCategories.Count(), _db.Languages.Count(), _db.Nutrients.Count(), _db.Sources.Count() };

            LookupDataSeeder.Seed(_db);

            var after = new[] { _db.FoodCategories.Count(), _db.Languages.Count(), _db.Nutrients.Count(), _db.Sources.Count() };
            CollectionAssert.AreEqual(before, after);
        }

        // ---------- round trip ----------

        [TestMethod]
        public void FullFoodGraph_RoundTrips_WithUnicodeNamesAndExactDecimals()
        {
            var en = _db.Languages.Single(l => l.Code == "en");
            var te = _db.Languages.Single(l => l.Code == "te");
            var hi = _db.Languages.Single(l => l.Code == "hi");
            var protein = _db.Nutrients.Single(n => n.Code == "PROTEIN");
            var food = NewTestFood();

            food.Names.Add(new FoodName { Language = en, Name = "Test food", IsPrimary = true });
            food.Names.Add(new FoodName { Language = te, Name = "పరీక్ష ఆహారం", Transliteration = "pariksha aharam", IsPrimary = true });
            food.Names.Add(new FoodName { Language = hi, Name = "परीक्षण भोजन", Transliteration = "parikshan bhojan", IsPrimary = true });
            food.Varieties.Add(new FoodVariety { Name = "Test variety" });
            food.Images.Add(new FoodImage { FilePath = "Uploads/foods/fruits/test-" + Guid.NewGuid().ToString("N") + ".webp", ContentType = "image/webp", AltText = "Test", FileSizeBytes = 1 });
            food.HealthNotes.Add(new FoodHealthNote { NoteType = HealthNoteType.Benefit, Language = en, Title = "Test", Body = "Test body" });

            var profile = NewProfile(food);
            profile.Values.Add(new NutrientValue { Nutrient = protein, Amount = 12.345m });
            profile.History.Add(new NutritionProfileHistoryEntry { Action = NutritionProfileAction.Created, UserId = "test-user", UserDisplayName = "Test User" });
            _db.NutritionProfiles.Add(profile);
            _db.SaveChanges();

            var saved = _db.Foods.AsNoTracking()
                .Include(f => f.Names).Include(f => f.NutritionProfiles.Select(p => p.Values))
                .Single(f => f.Id == food.Id);

            Assert.AreEqual("పరీక్ష ఆహారం", saved.Names.Single(n => n.LanguageId == te.Id).Name);
            Assert.AreEqual("परीक्षण भोजन", saved.Names.Single(n => n.LanguageId == hi.Id).Name);
            Assert.AreEqual(12.345m, saved.NutritionProfiles.Single().Values.Single().Amount);
            Assert.AreEqual(VerificationStatus.Unverified, saved.NutritionProfiles.Single().VerificationStatus, "New profiles start unverified.");
            Assert.AreNotEqual(default(DateTime), saved.CreatedAtUtc, "Audit timestamp stamped.");
            Assert.IsNotNull(saved.RowVersion, "Row version generated.");
        }

        // ---------- constraints ----------

        [TestMethod]
        public void DuplicateFoodSlug_IsRejected()
        {
            _db.Foods.Add(NewTestFood("dup"));
            _db.SaveChanges();
            _db.Foods.Add(NewTestFood("dup"));

            AssertThrows<DbUpdateException>(() => _db.SaveChanges());
        }

        [TestMethod]
        public void DuplicateNameInSameLanguage_IsRejected()
        {
            var te = _db.Languages.Single(l => l.Code == "te");
            var food = NewTestFood();
            food.Names.Add(new FoodName { Language = te, Name = "పరీక్ష" });
            food.Names.Add(new FoodName { Language = te, Name = "పరీక్ష" });
            _db.Foods.Add(food);

            AssertThrows<DbUpdateException>(() => _db.SaveChanges());
        }

        [TestMethod]
        public void NutritionProfile_WithoutSourceReference_FailsValidation()
        {
            var profile = NewProfile(NewTestFood());
            profile.SourceReference = null;
            _db.NutritionProfiles.Add(profile);

            AssertThrows<DbEntityValidationException>(() => _db.SaveChanges());
        }

        [TestMethod]
        public void NutritionProfile_WithUnknownSource_IsRejected()
        {
            var profile = NewProfile(NewTestFood());
            profile.SourceId = -1;
            _db.NutritionProfiles.Add(profile);

            AssertThrows<DbUpdateException>(() => _db.SaveChanges());
        }

        [TestMethod]
        public void SameNutrientTwiceInOneProfile_IsRejected()
        {
            var profile = NewProfile(NewTestFood());
            profile.Values.Add(new NutrientValue { NutrientId = _db.Nutrients.Single(n => n.Code == "PROTEIN").Id, Amount = 1m });
            _db.NutritionProfiles.Add(profile);
            _db.SaveChanges();

            AssertThrows<SqlException>(() => _db.Database.ExecuteSqlCommand(
                "INSERT INTO dbo.NutrientValues (NutritionProfileId, NutrientId, Amount) VALUES (@p0, @p1, 2)",
                profile.Id, profile.Values.Single().NutrientId));
        }

        // ---------- delete rules ----------

        [TestMethod]
        public void DeletingCategoryInUse_IsBlocked()
        {
            var food = NewTestFood();
            _db.Foods.Add(food);
            _db.SaveChanges();

            AssertThrows<SqlException>(() => _db.Database.ExecuteSqlCommand(
                "DELETE FROM dbo.FoodCategories WHERE Id = @p0", food.FoodCategoryId));
        }

        [TestMethod]
        public void DeletingSourceCitedByProfile_IsBlocked()
        {
            var profile = NewProfile(NewTestFood());
            _db.NutritionProfiles.Add(profile);
            _db.SaveChanges();

            AssertThrows<SqlException>(() => _db.Database.ExecuteSqlCommand(
                "DELETE FROM dbo.Sources WHERE Id = @p0", profile.SourceId));
        }

        [TestMethod]
        public void DeletingFoodWithoutHistory_CascadesToItsOwnRows()
        {
            var food = NewTestFood();
            food.Names.Add(new FoodName { LanguageId = _db.Languages.Single(l => l.Code == "en").Id, Name = "Cascade test" });
            food.Varieties.Add(new FoodVariety { Name = "V" });
            var profile = NewProfile(food);
            profile.Values.Add(new NutrientValue { NutrientId = _db.Nutrients.Single(n => n.Code == "ENERGY").Id, Amount = 1m });
            _db.NutritionProfiles.Add(profile);
            _db.SaveChanges();
            var foodId = food.Id;
            var profileId = profile.Id;

            _db.Database.ExecuteSqlCommand("DELETE FROM dbo.Foods WHERE Id = @p0", foodId);

            Assert.AreEqual(0, _db.FoodNames.Count(n => n.FoodId == foodId));
            Assert.AreEqual(0, _db.FoodVarieties.Count(v => v.FoodId == foodId));
            Assert.AreEqual(0, _db.NutritionProfiles.Count(p => p.FoodId == foodId));
            Assert.AreEqual(0, _db.NutrientValues.Count(v => v.NutritionProfileId == profileId));
        }

        [TestMethod]
        public void DeletingFoodWithVerificationHistory_IsBlocked_SoHistoryIsPreserved()
        {
            var profile = NewProfile(NewTestFood());
            profile.History.Add(new NutritionProfileHistoryEntry { Action = NutritionProfileAction.Created, UserId = "test-user", UserDisplayName = "Test User" });
            _db.NutritionProfiles.Add(profile);
            _db.SaveChanges();

            AssertThrows<SqlException>(() => _db.Database.ExecuteSqlCommand(
                "DELETE FROM dbo.Foods WHERE Id = @p0", profile.FoodId));
            Assert.AreEqual(1, _db.NutritionProfileHistory.Count(h => h.NutritionProfileId == profile.Id));
        }

        // ---------- concurrency ----------

        [TestMethod]
        public void ConcurrentEditOfFood_IsDetected()
        {
            var food = NewTestFood();
            _db.Foods.Add(food);
            _db.SaveChanges();

            // Simulate another admin saving first.
            _db.Database.ExecuteSqlCommand("UPDATE dbo.Foods SET Description = N'changed elsewhere' WHERE Id = @p0", food.Id);

            food.Name = food.Name + " (edited)";
            AssertThrows<DbUpdateConcurrencyException>(() => _db.SaveChanges());
        }
    }
}
