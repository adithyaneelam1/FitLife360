using System;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Foods;
using FitLife360.Services.Reference;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>Search, details and delete rules of SourceService/CategoryService (FitLife360_Test, rolled back).</summary>
    [TestClass]
    [TestCategory("Integration")]
    public class ReferenceServicesIntegrationTests
    {
        private static readonly Actor Admin = new Actor("test-admin-1", "Test Admin", new[] { RoleNames.Admin });
        private static readonly Actor Editor = new Actor("test-editor-1", "Test Editor", new[] { RoleNames.FoodEditor });

        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private SourceService _sources;
        private CategoryService _categories;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
                TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();
            _sources = new SourceService(_db);
            _categories = new CategoryService(_db);
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
        }

        private static string Key() => Guid.NewGuid().ToString("N").Substring(0, 8);

        [TestMethod]
        public async Task SourceSearch_FiltersByTextTypeAndStatus_AndPages()
        {
            var key = Key();
            for (var i = 1; i <= 3; i++)
            {
                Assert.IsTrue((await _sources.CreateAsync(new SourceInput { ShortName = "ZqSrch " + key + " " + i, Title = "Search test", SourceType = SourceType.Book, Priority = 50 }, Editor)).Succeeded);
            }

            var page1 = await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key, PageSize = 2 });
            Assert.AreEqual(3, page1.TotalCount);
            Assert.AreEqual(2, page1.Items.Count);
            Assert.AreEqual(2, page1.TotalPages);
            Assert.IsTrue(page1.HasNext);
            var page2 = await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key, PageSize = 2, Page = 2 });
            Assert.AreEqual(1, page2.Items.Count);
            Assert.AreEqual(3, page2.FirstItem);

            Assert.AreEqual(0, (await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key, Type = SourceType.Website })).TotalCount);

            var id = page1.Items.First().Id;
            Assert.IsTrue((await _sources.SetActiveAsync(id, false, Admin)).Succeeded);
            Assert.AreEqual(2, (await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key })).TotalCount, "Active by default.");
            Assert.AreEqual(1, (await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key, Status = ActiveFilter.Inactive })).TotalCount);
            Assert.AreEqual(3, (await _sources.SearchAsync(new SourceListCriteria { Query = "ZqSrch " + key, Status = ActiveFilter.All })).TotalCount);
        }

        [TestMethod]
        public async Task SourceDetails_CountsEveryKindOfCitation()
        {
            var source = (await _sources.CreateAsync(new SourceInput { ShortName = "ZqUse " + Key(), Title = "Usage", SourceType = SourceType.Other, Priority = 50 }, Editor)).Value;
            Assert.IsFalse((await _sources.GetDetailsAsync(source)).Usage.IsInUse);

            var foods = new FoodService(_db);
            var food = (await foods.CreateAsync(new FoodInput { CategoryId = _db.FoodCategories.First().Id, Name = "ZqUse food " + Key() }, Editor)).Value;
            Assert.IsTrue((await foods.AddReferenceAsync(food, source, null, Editor)).Succeeded);
            Assert.IsTrue((await foods.AddHealthNoteAsync(food, new HealthNoteInput { NoteType = HealthNoteType.Benefit, LanguageId = _db.Languages.Single(l => l.Code == "en").Id, Title = "T", Body = "B", SourceId = source }, Editor)).Succeeded);

            var usage = (await _sources.GetDetailsAsync(source)).Usage;
            Assert.AreEqual(0, usage.ProfileCount);
            Assert.AreEqual(1, usage.HealthNoteCount);
            Assert.AreEqual(1, usage.ReferenceCount);
            Assert.IsTrue(usage.IsInUse);
            Assert.AreEqual(OperationErrorKind.Conflict, (await _sources.DeleteAsync(source, Admin)).ErrorKind);
            Assert.IsNull(await _sources.GetDetailsAsync(-1));
        }

        [TestMethod]
        public async Task CategorySearch_IncludesTranslationsAndCounts()
        {
            var id = (await _categories.CreateAsync(new CategoryInput { Name = "ZqCatS " + Key() }, Admin)).Value;
            var telugu = _db.Languages.Single(l => l.Code == "te").Id;
            Assert.IsTrue((await _categories.SetTranslationAsync(id, telugu, "పరీక్షవర్గం", Admin)).Succeeded);

            var byTranslation = await _categories.SearchAsync(new CategoryListCriteria { Query = "పరీక్షవర్గం" });
            var item = byTranslation.Items.Single();
            Assert.AreEqual(id, item.Id);
            Assert.AreEqual("పరీక్షవర్గం", item.Translations.Single(t => t.LanguageCode == "te").Name);
            Assert.IsTrue(item.Translations.Single(t => t.LanguageCode == "hi").IsMissing);
            Assert.IsFalse(item.Translations.Any(t => t.LanguageCode == "en"), "English is the category name itself.");

            var all = await _categories.SearchAsync(new CategoryListCriteria());
            Assert.IsTrue(all.TotalCount >= 9);
            var fruits = all.Items.Single(c => c.Slug == "fruits");
            Assert.AreEqual(_db.Foods.Count(f => f.FoodCategoryId == fruits.Id), fruits.FoodCount);
        }

        [TestMethod]
        public async Task CategoryDelete_OnlyWhenUnused_AndAdminOnly()
        {
            var unused = (await _categories.CreateAsync(new CategoryInput { Name = "ZqDel " + Key() }, Admin)).Value;
            await _categories.SetTranslationAsync(unused, _db.Languages.Single(l => l.Code == "hi").Id, "परीक्षण", Admin);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _categories.DeleteAsync(unused, Editor)).ErrorKind);
            Assert.IsTrue((await _categories.GetDetailsAsync(unused)).CanDelete);
            Assert.IsTrue((await _categories.DeleteAsync(unused, Admin)).Succeeded);
            Assert.IsNull(await _categories.GetDetailsAsync(unused));

            var used = (await _categories.CreateAsync(new CategoryInput { Name = "ZqUsed " + Key() }, Admin)).Value;
            var food = await new FoodService(_db).CreateAsync(new FoodInput { CategoryId = used, Name = "ZqUsed food " + Key() }, Editor);
            Assert.IsTrue(food.Succeeded);
            Assert.IsFalse((await _categories.GetDetailsAsync(used)).CanDelete);
            Assert.AreEqual(OperationErrorKind.Conflict, (await _categories.DeleteAsync(used, Admin)).ErrorKind);
            Assert.IsTrue((await _categories.SetActiveAsync(used, false, Admin)).Succeeded, "Deactivation remains available.");
        }
    }
}
