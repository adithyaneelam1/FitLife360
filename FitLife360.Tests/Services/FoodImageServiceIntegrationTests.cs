using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using FitLife360.Services.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    /// <summary>
    /// Food image management against the test database (rolled back) with files in a temp folder
    /// (deleted afterwards). Images are generated in memory; foods are throw-away "ZqTest" items.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public class FoodImageServiceIntegrationTests
    {
        private static readonly Actor Admin1 = new Actor("test-admin-1", "Test Admin One", new[] { RoleNames.Admin });
        private static readonly Actor Editor = new Actor("test-editor-1", "Test Editor", new[] { RoleNames.FoodEditor });
        private static readonly Actor Member = new Actor("test-member-1", "Test Member", new[] { RoleNames.Member });
        private static readonly Actor Trainer = new Actor("test-trainer-1", "Test Trainer", new[] { RoleNames.Trainer });

        private TransactionScope _scope;
        private FitLife360DbContext _db;
        private string _root;
        private FileSystemFoodImageStorage _storage;
        private FoodService _foods;
        private FoodImageService _images;
        private int _fruits, _vegetables, _te, _hi;

        [TestInitialize]
        public void Begin()
        {
            _scope = new TransactionScope(TransactionScopeOption.RequiresNew,
                new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
                TransactionScopeAsyncFlowOption.Enabled);
            _db = new FitLife360DbContext();
            _db.Database.Connection.Open();

            _root = Path.Combine(Path.GetTempPath(), "FitLife360-ImageSvc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _storage = new FileSystemFoodImageStorage(_root);
            _foods = new FoodService(_db, _storage);
            _images = new FoodImageService(_db, _storage);

            _fruits = _db.FoodCategories.Single(c => c.Slug == "fruits").Id;
            _vegetables = _db.FoodCategories.Single(c => c.Slug == "vegetables").Id;
            _te = _db.Languages.Single(l => l.Code == "te").Id;
            _hi = _db.Languages.Single(l => l.Code == "hi").Id;
        }

        [TestCleanup]
        public void Rollback()
        {
            _db.Dispose();
            _scope.Dispose();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static string Key() => Guid.NewGuid().ToString("N").Substring(0, 8);

        private static void Ok(OperationResult r) => Assert.IsTrue(r.Succeeded, r.ToString());

        private async Task<int> NewFoodAsync(int? category = null)
        {
            var r = await _foods.CreateAsync(new FoodInput { CategoryId = category ?? _fruits, Name = "ZqTest Image food " + Key(), Description = "Test." }, Editor);
            Ok(r);
            return r.Value;
        }

        private static FoodImageUploadInput Upload(byte[] content = null, string fileName = "photo.jpg", string license = "CC BY 4.0", bool primary = false)
        {
            return new FoodImageUploadInput
            {
                Content = content ?? TestImages.Jpeg(),
                FileName = fileName,
                AltText = "Test image " + Key(),
                Credit = "Test photographer",
                License = license,
                SourceUrl = "https://example.org/photo",
                MakePrimary = primary
            };
        }

        private async Task<int> UploadOkAsync(int foodId, bool primary = false, byte[] content = null)
        {
            var r = await _images.UploadAsync(foodId, Upload(content, primary: primary), Editor);
            Ok(r);
            return r.Value;
        }

        private int FileCount(string folder)
        {
            var dir = Path.Combine(_root, "Uploads", "foods", folder);
            return Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0;
        }

        private FitLife360.Core.Entities.Foods.FoodImage Image(int id) => _db.FoodImages.AsNoTracking().Single(i => i.Id == id);

        // ------------------------------------------------------------------ upload

        [TestMethod]
        public async Task Upload_FirstImage_IsPrimary_StoredInCategoryFolder_AndAudited()
        {
            var food = await NewFoodAsync();

            var id = await UploadOkAsync(food);

            var image = Image(id);
            Assert.IsTrue(image.IsPrimary);
            StringAssert.Matches(image.FilePath, new System.Text.RegularExpressions.Regex("^Uploads/foods/fruits/[0-9a-f]{32}\\.jpg$"));
            Assert.AreEqual("image/jpeg", image.ContentType);
            Assert.AreEqual("CC BY 4.0", image.License);
            Assert.IsTrue(_storage.Exists(image.FilePath));
            Assert.AreEqual(new FileInfo(Path.Combine(_root, image.FilePath)).Length, image.FileSizeBytes);
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == food && a.Action == FoodAuditAction.ImageAdded));
        }

        [TestMethod]
        public async Task Upload_Png_KeepsPngFormat()
        {
            var food = await NewFoodAsync();
            var r = await _images.UploadAsync(food, Upload(TestImages.Png(), "leaf.png"), Editor);
            Ok(r);
            var image = Image(r.Value);
            StringAssert.EndsWith(image.FilePath, ".png");
            Assert.AreEqual("image/png", image.ContentType);
        }

        [TestMethod]
        public async Task MembersAndTrainers_CannotUpload_AndNoFileIsWritten()
        {
            var food = await NewFoodAsync();

            Assert.AreEqual(OperationErrorKind.Forbidden, (await _images.UploadAsync(food, Upload(), Member)).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Forbidden, (await _images.UploadAsync(food, Upload(), Trainer)).ErrorKind);
            Assert.AreEqual(0, FileCount("fruits"));
        }

        [TestMethod]
        public async Task CreditAndLicence_AreRequired()
        {
            var food = await NewFoodAsync();
            var input = Upload();
            input.Credit = " ";
            input.License = null;

            var r = await _images.UploadAsync(food, input, Editor);

            Assert.AreEqual(OperationErrorKind.Validation, r.ErrorKind);
            StringAssert.Contains(r.ToString(), "Credit is required");
            StringAssert.Contains(r.ToString(), "Licence is required");
            Assert.AreEqual(0, FileCount("fruits"));
        }

        [TestMethod]
        public async Task Licence_MustBeListed_AndOtherNeedsDescription()
        {
            var food = await NewFoodAsync();

            StringAssert.Contains((await _images.UploadAsync(food, Upload(license: "All rights reserved"), Editor)).ToString(), "listed licences");
            StringAssert.Contains((await _images.UploadAsync(food, Upload(license: "Other"), Editor)).ToString(), "Describe the licence");

            var other = Upload(license: "Other");
            other.LicenseOther = "Used with written permission of the grower";
            var id = (await _images.UploadAsync(food, other, Editor)).Value;
            Assert.AreEqual("Other: Used with written permission of the grower", Image(id).License);
        }

        [TestMethod]
        public async Task SourceUrl_IsOptional_ButMustBeHttp()
        {
            var food = await NewFoodAsync();

            var noUrl = Upload();
            noUrl.SourceUrl = null;
            Ok(await _images.UploadAsync(food, noUrl, Editor));

            var script = Upload();
            script.SourceUrl = "javascript:alert(1)";
            StringAssert.Contains((await _images.UploadAsync(food, script, Editor)).ToString(), "http://");
        }

        [TestMethod]
        public async Task WrongTypes_AreRejected_WhateverTheFileName()
        {
            var food = await NewFoodAsync();

            StringAssert.Contains((await _images.UploadAsync(food, Upload(TestImages.WebPHeader(), "photo.jpg"), Editor)).ToString(), "WebP");
            StringAssert.Contains((await _images.UploadAsync(food, Upload(TestImages.Jpeg(), "photo.gif"), Editor)).ToString(), "Only JPG and PNG");
            StringAssert.Contains((await _images.UploadAsync(food, Upload(TestImages.Jpeg(), "photo.jpg.aspx"), Editor)).ToString(), "Only JPG and PNG");
            StringAssert.Contains((await _images.UploadAsync(food, Upload(TestImages.Png(399, 300)), Editor)).ToString(), "400 x 300");
            Assert.AreEqual(0, FileCount("fruits"));
        }

        [TestMethod]
        public async Task AtMostTenImages_PerFood()
        {
            var food = await NewFoodAsync();
            var small = TestImages.Jpeg(400, 300);
            for (var i = 0; i < FoodImageRules.MaxImagesPerFood; i++)
            {
                await UploadOkAsync(food, content: small);
            }

            var r = await _images.UploadAsync(food, Upload(small), Editor);

            Assert.AreEqual(OperationErrorKind.Validation, r.ErrorKind);
            StringAssert.Contains(r.ToString(), "maximum");
            Assert.AreEqual(10, FileCount("fruits"));
        }

        [TestMethod]
        public async Task ArchivedFood_CannotGetImages()
        {
            var food = await NewFoodAsync();
            Ok(await _foods.ArchiveAsync(food, Admin1));

            Assert.AreEqual(OperationErrorKind.Conflict, (await _images.UploadAsync(food, Upload(), Editor)).ErrorKind);
        }

        // ------------------------------------------------------------------ primary image

        [TestMethod]
        public async Task OnlyOnePrimary_WhenUploadingAndSwitching()
        {
            var food = await NewFoodAsync();
            var first = await UploadOkAsync(food);
            var second = await UploadOkAsync(food, primary: true);

            Assert.IsFalse(Image(first).IsPrimary);
            Assert.IsTrue(Image(second).IsPrimary);

            Ok(await _images.SetPrimaryAsync(first, Editor));
            Assert.IsTrue(Image(first).IsPrimary);
            Assert.IsFalse(Image(second).IsPrimary);
            Assert.AreEqual(1, _db.FoodImages.Count(i => i.FoodId == food && i.IsPrimary));
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == food && a.Action == FoodAuditAction.PrimaryImageChanged));
        }

        [TestMethod]
        public async Task DeletingPrimary_PromotesNext_AndRemovesFileAfterCommit()
        {
            var food = await NewFoodAsync();
            var first = await UploadOkAsync(food);
            var second = await UploadOkAsync(food);
            var path = Image(first).FilePath;

            Ok(await _images.DeleteAsync(first, Editor));

            Assert.IsFalse(_db.FoodImages.Any(i => i.Id == first));
            Assert.IsTrue(Image(second).IsPrimary);
            Assert.IsFalse(_storage.Exists(path), "file removed");
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == food && a.Action == FoodAuditAction.ImageRemoved));
        }

        [TestMethod]
        public async Task PublishedFood_KeepsItsLastImage()
        {
            var food = await NewFoodAsync();
            var only = await UploadOkAsync(food);
            var entity = _db.Foods.Single(f => f.Id == food);
            entity.Status = FoodStatus.Published; // publishing rules are covered elsewhere
            await _db.SaveChangesAsync();

            var r = await _images.DeleteAsync(only, Admin1);

            Assert.AreEqual(OperationErrorKind.Conflict, r.ErrorKind);
            Assert.IsTrue(_storage.Exists(Image(only).FilePath));
        }

        [TestMethod]
        public async Task UpdateDetails_RequiresCreditAndLicence_AndIsAudited()
        {
            var food = await NewFoodAsync();
            var id = await UploadOkAsync(food);

            var bad = await _images.UpdateDetailsAsync(id, new FoodImageDetailsInput { AltText = "Mango", Credit = "", License = "" }, Editor);
            Assert.AreEqual(OperationErrorKind.Validation, bad.ErrorKind);

            Ok(await _images.UpdateDetailsAsync(id, new FoodImageDetailsInput { AltText = "Ripe mango", Credit = "FitLife360", License = "Owned by FitLife360" }, Editor));
            var image = Image(id);
            Assert.AreEqual("Ripe mango", image.AltText);
            Assert.AreEqual("Owned by FitLife360", image.License);
            Assert.IsNull(image.SourceUrl);
            Assert.IsTrue(_db.FoodAuditLog.Any(a => a.FoodId == food && a.Action == FoodAuditAction.ImageUpdated));
        }

        [TestMethod]
        public async Task StaleImageRowVersion_IsReportedAsConflict()
        {
            var food = await NewFoodAsync();
            var id = await UploadOkAsync(food);

            var original = _db.FoodImages.AsNoTracking().Single(i => i.Id == id).RowVersion;
            Assert.IsNotNull(original, "FoodImages.RowVersion should be populated by SQL Server.");

            Ok(await _images.UpdateDetailsAsync(id, new FoodImageDetailsInput { AltText = "First edit", Credit = "FitLife360", License = "Owned by FitLife360" }, Editor, original));

            var stale = await _images.UpdateDetailsAsync(id, new FoodImageDetailsInput { AltText = "Second edit", Credit = "FitLife360", License = "Owned by FitLife360" }, Editor, original);
            Assert.AreEqual(OperationErrorKind.Conflict, stale.ErrorKind);
            Assert.AreEqual(ServiceBase.ConcurrencyMessage, stale.Errors.Single());
            Assert.AreEqual("First edit", _db.FoodImages.AsNoTracking().Single(i => i.Id == id).AltText);
        }

        // ------------------------------------------------------------------ category change

        [TestMethod]
        public async Task CategoryChange_MovesImages_ToNewFolder()
        {
            var food = await NewFoodAsync();
            var a = await UploadOkAsync(food);
            var b = await UploadOkAsync(food, content: TestImages.Png());
            var oldA = Image(a).FilePath;
            var oldB = Image(b).FilePath;
            var name = _db.Foods.Where(f => f.Id == food).Select(f => f.Name).Single();

            Ok(await _foods.UpdateAsync(food, new FoodInput { CategoryId = _vegetables, Name = name, Description = "Test." }, null, Editor));

            var newA = Image(a).FilePath;
            var newB = Image(b).FilePath;
            StringAssert.StartsWith(newA, "Uploads/foods/vegetables/");
            StringAssert.StartsWith(newB, "Uploads/foods/vegetables/");
            StringAssert.EndsWith(newB, ".png");
            Assert.IsTrue(_storage.Exists(newA) && _storage.Exists(newB), "new files exist");
            Assert.IsFalse(_storage.Exists(oldA) || _storage.Exists(oldB), "old files removed after commit");
            Assert.AreEqual(0, FileCount("fruits"));
            Assert.AreEqual(2, FileCount("vegetables"));
            Assert.IsTrue(_db.FoodAuditLog.Any(x => x.FoodId == food && x.Action == FoodAuditAction.ImagesMoved));
        }

        [TestMethod]
        public async Task CategoryChange_ThatFailsToSave_LeavesImagesWhereTheyWere()
        {
            var food = await NewFoodAsync();
            var a = await UploadOkAsync(food);
            var oldA = Image(a).FilePath;
            var name = _db.Foods.Where(f => f.Id == food).Select(f => f.Name).Single();
            var staleVersion = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 };

            var r = await _foods.UpdateAsync(food, new FoodInput { CategoryId = _vegetables, Name = name }, staleVersion, Editor);

            Assert.AreEqual(OperationErrorKind.Conflict, r.ErrorKind);
            Assert.IsTrue(_storage.Exists(oldA), "original file kept");
            Assert.AreEqual(1, FileCount("fruits"));
            Assert.AreEqual(0, FileCount("vegetables"), "copies removed");
        }

        [TestMethod]
        public async Task CategoryChange_WithMissingImageFile_ChangesNothing()
        {
            var food = await NewFoodAsync();
            var a = await UploadOkAsync(food);
            var b = await UploadOkAsync(food);
            _storage.Delete(Image(b).FilePath);
            var name = _db.Foods.Where(f => f.Id == food).Select(f => f.Name).Single();

            var r = await _foods.UpdateAsync(food, new FoodInput { CategoryId = _vegetables, Name = name }, null, Editor);

            Assert.AreEqual(OperationErrorKind.Conflict, r.ErrorKind);
            StringAssert.Contains(r.ToString(), "nothing was changed");
            Assert.AreEqual(_fruits, _db.Foods.AsNoTracking().Single(f => f.Id == food).FoodCategoryId);
            StringAssert.StartsWith(Image(a).FilePath, "Uploads/foods/fruits/");
            Assert.AreEqual(1, FileCount("fruits"));
            Assert.AreEqual(0, FileCount("vegetables"));
        }

        [TestMethod]
        public async Task CategoryChange_WithoutImages_NeedsNoStorage()
        {
            var food = await NewFoodAsync();
            var name = _db.Foods.Where(f => f.Id == food).Select(f => f.Name).Single();

            Ok(await new FoodService(_db).UpdateAsync(food, new FoodInput { CategoryId = _vegetables, Name = name }, null, Editor));
        }

        // ------------------------------------------------------------------ editor & list read models

        [TestMethod]
        public async Task Editor_ShowsNamesVarietiesImagesChecklistAndHistory()
        {
            var food = await NewFoodAsync();
            Ok(await _foods.AddNameAsync(food, new FoodNameInput { LanguageId = _te, Name = "మామిడి", IsPrimary = true }, Editor));
            Ok(await _foods.AddNameAsync(food, new FoodNameInput { LanguageId = _hi, Name = "आम", Transliteration = "aam", IsPrimary = true }, Editor));
            Ok(await _foods.AddVarietyAsync(food, new FoodVarietyInput { Name = "Banganapalli" }, Editor));
            await UploadOkAsync(food);
            var primary = await UploadOkAsync(food, primary: true);

            var data = await _foods.GetEditorAsync(food);

            Assert.AreEqual("మామిడి", data.TeluguName);
            Assert.AreEqual("आम", data.HindiName);
            Assert.AreEqual(1, data.Names.Count(n => n.IsMainName));
            Assert.AreEqual("fruits", data.CategoryImageFolder);
            Assert.AreEqual(1, data.Varieties.Count);
            Assert.IsTrue(data.Varieties[0].CanRemove);
            Assert.AreEqual(2, data.Images.Count);
            Assert.AreEqual(primary, data.Images[0].Id, "primary image listed first");
            Assert.IsTrue(data.Checklist.Count > 0);
            Assert.IsTrue(data.RecentChanges.Count > 0);
            Assert.IsNotNull(data.RowVersion);
            Assert.IsNull(await _foods.GetEditorAsync(-1));
        }

        [TestMethod]
        public async Task AdminList_ShowsImageSummary()
        {
            var food = await NewFoodAsync();
            var primary = await UploadOkAsync(food);
            await UploadOkAsync(food);
            var name = _db.Foods.Where(f => f.Id == food).Select(f => f.Name).Single();

            var item = (await _foods.GetAdminListAsync(new AdminFoodListCriteria { Query = name })).Items.Single();

            Assert.AreEqual(2, item.ImageCount);
            Assert.IsTrue(item.HasPrimaryImage);
            Assert.AreEqual(Image(primary).FilePath, item.PrimaryImagePath);
        }
    }
}
