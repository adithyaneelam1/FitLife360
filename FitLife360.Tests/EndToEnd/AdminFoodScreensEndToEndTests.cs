using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FitLife360.Common.Constants;
using FitLife360.Core.Enums;
using FitLife360.Data;
using FitLife360.Tests.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// End-to-end tests of Food Management (Phase 2, Step 4) on the TEST site (FitLife360_Test):
    /// list, add, Overview, Names, Varieties, Images (real multipart uploads) and the Uploads lock-down.
    /// Uses temporary e2e-…@example.test accounts and "ZqE2E…" foods; removes them and their image
    /// files afterwards. Test images are generated in memory.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class AdminFoodScreensEndToEndTests
    {
        private const string Prefix = "ZqE2E";

        private readonly List<string> _emails = new List<string>();
        private readonly List<string> _strayFiles = new List<string>();
        private string _key;

        private static string SiteRoot => Path.GetDirectoryName(Path.GetFullPath(AppDataPath).TrimEnd('\\'));

        [TestInitialize]
        public void Initialize()
        {
            RequireTestSite();
            _key = Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        [TestCleanup]
        public void Cleanup()
        {
            DeleteAccounts(_emails);
            using (var db = new FitLife360DbContext())
            {
                var files = db.FoodImages.Where(i => i.Food.Name.StartsWith(Prefix)).Select(i => i.FilePath).ToList();
                const string foods = "SELECT Id FROM dbo.Foods WHERE Name LIKE 'ZqE2E%'";
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.FoodAuditLog WHERE FoodId IN (" + foods + ")");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.Foods WHERE Name LIKE 'ZqE2E%'");
                _strayFiles.AddRange(files);
            }

            foreach (var relative in _strayFiles.Distinct())
            {
                var physical = Path.Combine(SiteRoot, relative.Replace('/', '\\'));
                if (physical.StartsWith(Path.Combine(SiteRoot, "Uploads"), StringComparison.OrdinalIgnoreCase) && File.Exists(physical))
                {
                    File.Delete(physical);
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        private TestBrowser As(params string[] roles)
        {
            var email = NewEmail(roles.Length == 0 ? "member" : roles[0].ToLowerInvariant());
            _emails.Add(email);
            var password = CreateAccount(email, roles.Length == 0 ? new[] { RoleNames.Member } : roles);
            return SignIn(email, password);
        }

        private static string FieldError(string html, string field)
        {
            var match = Regex.Match(html, "data-valmsg-for=\"" + Regex.Escape(field) + "\"[^>]*>([^<]*)<");
            return match.Success ? match.Groups[1].Value : string.Empty;
        }

        private static int CategoryId(string slug)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.FoodCategories.Where(c => c.Slug == slug).Select(c => c.Id).Single();
            }
        }

        /// <summary>Adds a food through the Add food screen; returns its id.</summary>
        private int CreateFood(TestBrowser browser, string name = null, string category = "fruits")
        {
            var form = browser.Get("/admin/foods/create");
            Assert.AreEqual(200, form.Status);
            var created = browser.PostFrom(form, "/admin/foods/create", new Dictionary<string, string>
            {
                { "Name", name ?? Prefix + " Banana " + _key },
                { "CategoryId", CategoryId(category).ToString() },
                { "ScientificName", "Musa spp." },
                { "Description", "E2E test description." }
            });
            Assert.AreEqual(302, created.Status, "create food");
            var match = Regex.Match(created.Location, @"/admin/foods/edit/(\d+)", RegexOptions.IgnoreCase);
            Assert.IsTrue(match.Success, created.Location);
            return int.Parse(match.Groups[1].Value);
        }

        private static Dictionary<string, string> ImageFields(string alt = "E2E ripe bananas", string credit = "E2E photographer", string license = "CC BY 4.0", bool primary = false)
        {
            return new Dictionary<string, string>
            {
                { "ImageForm.AltText", alt },
                { "ImageForm.Credit", credit },
                { "ImageForm.License", license },
                { "ImageForm.LicenseOther", "" },
                { "ImageForm.SourceUrl", "https://example.test/photo" },
                { "ImageForm.MakePrimary", primary ? "true" : "false" }
            };
        }

        private static TestResponse Upload(TestBrowser browser, int foodId, byte[] content, string fileName = "bananas.jpg", string contentType = "image/jpeg", Dictionary<string, string> fields = null)
        {
            var page = browser.Get("/admin/foods/images/" + foodId);
            Assert.AreEqual(200, page.Status);
            return browser.PostFileFrom(page, "/admin/foods/uploadimage/" + foodId, fields ?? ImageFields(), "ImageForm.Image", fileName, contentType, content);
        }

        private static List<FitLife360.Core.Entities.Foods.FoodImage> ImagesOf(int foodId)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.FoodImages.AsNoTracking().Where(i => i.FoodId == foodId).OrderBy(i => i.Id).ToList();
            }
        }

        private static bool FileOnSite(string relative) => File.Exists(Path.Combine(SiteRoot, relative.Replace('/', '\\')));

        // ------------------------------------------------------------------ access

        [TestMethod]
        public void Anonymous_IsSentToLogin_MembersAndTrainersAreForbidden()
        {
            var anonymous = new TestBrowser(BaseUrl);
            foreach (var path in new[] { "/admin/foods", "/admin/foods/create" })
            {
                var r = anonymous.Get(path);
                Assert.AreEqual(302, r.Status, path);
                StringAssert.Contains(r.Location, "/Account/Login", path);
            }

            Assert.AreEqual(403, As().Get("/admin/foods").Status, "member");
            Assert.AreEqual(403, As(RoleNames.Trainer).Get("/admin/foods/create").Status, "trainer");
        }

        [TestMethod]
        public void FoodEditor_SeesFoodsInNavigation_AndCannotArchive()
        {
            var editor = As(RoleNames.FoodEditor);
            var list = editor.Get("/admin/foods");
            Assert.AreEqual(200, list.Status);
            Assert.IsTrue(Regex.IsMatch(list.Body, "href=\"/admin/foods\"", RegexOptions.IgnoreCase), "Foods nav link");
            StringAssert.Contains(list.Body, "aria-current=\"page\"");

            var id = CreateFood(editor);
            var overview = editor.Get("/admin/foods/edit/" + id);
            Assert.IsFalse(overview.Body.Contains("Archive (delete)"), "archive button is Admin-only");
            Assert.AreEqual(403, editor.PostFrom(overview, "/admin/foods/archive/" + id).Status, "archive POST is Admin-only");
        }

        [TestMethod]
        public void Post_WithoutAntiForgeryToken_IsRejected()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);

            var r = editor.Post("/admin/foods/savevariety/" + id, new Dictionary<string, string> { { "VarietyForm.Name", "No token" } });

            Assert.AreEqual(400, r.Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsFalse(db.FoodVarieties.Any(v => v.FoodId == id));
            }
        }

        // ------------------------------------------------------------------ list, add, overview

        [TestMethod]
        public void AddFood_ValidatesThenCreatesDraft_AndListFindsItByTeluguName()
        {
            var editor = As(RoleNames.FoodEditor);
            var form = editor.Get("/admin/foods/create");
            var invalid = editor.PostFrom(form, "/admin/foods/create", new Dictionary<string, string> { { "Name", "" }, { "CategoryId", "" } });
            Assert.AreEqual(200, invalid.Status);
            StringAssert.Contains(FieldError(invalid.Body, "Name"), "required");
            StringAssert.Contains(FieldError(invalid.Body, "CategoryId"), "category");

            var id = CreateFood(editor);
            var overview = editor.Get("/admin/foods/edit/" + id);
            Assert.AreEqual(200, overview.Status);
            StringAssert.Contains(overview.Body, "Ready to publish?");
            StringAssert.Contains(overview.Body, "Uploads/foods/fruits/");
            StringAssert.Contains(overview.Body, "Draft");

            var names = editor.Get("/admin/foods/names/" + id);
            var te = Lang("te");
            Assert.AreEqual(302, editor.PostFrom(names, "/admin/foods/savename/" + id, new Dictionary<string, string>
            {
                { "NameForm.LanguageId", te.ToString() }, { "NameForm.Name", "అరటిపండు" }, { "NameForm.Transliteration", "aratipandu " + _key }, { "NameForm.IsPrimary", "true" }
            }).Status);

            var byTelugu = editor.Get("/admin/foods?q=" + Uri.EscapeDataString("aratipandu " + _key));
            StringAssert.Contains(byTelugu.Body, Prefix + " Banana " + _key);
            StringAssert.Contains(byTelugu.Body, "అరటిపండు");
        }

        [TestMethod]
        public void Overview_Saves_AndStaleEditIsStopped()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);
            var page1 = editor.Get("/admin/foods/edit/" + id);
            var page2 = editor.Get("/admin/foods/edit/" + id);
            var version = Regex.Match(page1.Body, "name=\"Overview.RowVersion\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
            Assert.IsFalse(string.IsNullOrEmpty(version), "row version rendered");

            Func<TestResponse, string, TestResponse> save = (page, description) => editor.PostFrom(page, "/admin/foods/edit/" + id, new Dictionary<string, string>
            {
                { "Overview.Name", Prefix + " Banana " + _key },
                { "Overview.CategoryId", CategoryId("fruits").ToString() },
                { "Overview.Description", description },
                { "Overview.RowVersion", System.Net.WebUtility.HtmlDecode(version) }
            });

            Assert.AreEqual(302, save(page1, "First save.").Status);
            var stale = save(page2, "Second, stale save.");
            Assert.AreEqual(200, stale.Status);
            StringAssert.Contains(stale.Body, "Someone else changed this item");
            using (var db = new FitLife360DbContext())
            {
                Assert.AreEqual("First save.", db.Foods.Single(f => f.Id == id).Description);
            }
        }

        // ------------------------------------------------------------------ names & varieties

        [TestMethod]
        public void Names_AddEditMakePrimaryRemove_AndMainNameIsProtected()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);
            var hi = Lang("hi");
            Func<Dictionary<string, string>, TestResponse> save = fields => editor.PostFrom(editor.Get("/admin/foods/names/" + id), "/admin/foods/savename/" + id, fields);

            Assert.AreEqual(302, save(new Dictionary<string, string> { { "NameForm.LanguageId", hi.ToString() }, { "NameForm.Name", "केला" }, { "NameForm.Transliteration", "kela" } }).Status);
            Assert.AreEqual(302, save(new Dictionary<string, string> { { "NameForm.LanguageId", hi.ToString() }, { "NameForm.Name", "कदली" }, { "NameForm.Transliteration", "kadali" } }).Status);

            var duplicate = save(new Dictionary<string, string> { { "NameForm.LanguageId", hi.ToString() }, { "NameForm.Name", "केला" } });
            Assert.AreEqual(200, duplicate.Status);
            StringAssert.Contains(duplicate.Body, "already has the Hindi name");

            int kela, kadali, english;
            using (var db = new FitLife360DbContext())
            {
                kela = db.FoodNames.Single(n => n.FoodId == id && n.Name == "केला").Id;
                kadali = db.FoodNames.Single(n => n.FoodId == id && n.Name == "कदली").Id;
                english = db.FoodNames.Single(n => n.FoodId == id && n.IsPrimary && n.Language.Code == "en").Id;
                Assert.IsTrue(db.FoodNames.Single(n => n.Id == kela).IsPrimary, "first Hindi name is primary");
            }

            var namesPage = editor.Get("/admin/foods/names/" + id);
            StringAssert.Contains(namesPage.Body, "edit on Overview");
            Assert.IsFalse(namesPage.Body.Contains("removeName" + english), "no remove for the main name");

            var editPage = editor.Get("/admin/foods/names/" + id + "?edit=" + kadali);
            StringAssert.Contains(editPage.Body, "Edit name");
            Assert.AreEqual(302, editor.PostFrom(editPage, "/admin/foods/savename/" + id, new Dictionary<string, string>
            {
                { "NameForm.NameId", kadali.ToString() }, { "NameForm.LanguageId", hi.ToString() }, { "NameForm.Name", "कदली" }, { "NameForm.Transliteration", "kadli" }
            }).Status);

            Assert.AreEqual(302, editor.PostFrom(namesPage, "/admin/foods/makeprimaryname/" + id + "?nameId=" + kadali).Status);
            Assert.AreEqual(302, editor.PostFrom(namesPage, "/admin/foods/removename/" + id + "?nameId=" + kela).Status);
            Assert.AreEqual(404, editor.PostFrom(namesPage, "/admin/foods/removename/" + id + "?nameId=" + english + "999").Status, "name of another food");
            var mainRemove = editor.PostFrom(namesPage, "/admin/foods/removename/" + id + "?nameId=" + english);
            Assert.AreEqual(302, mainRemove.Status);
            StringAssert.Contains(editor.Follow(mainRemove).Body, "cannot be removed");

            using (var db = new FitLife360DbContext())
            {
                var hindi = db.FoodNames.Where(n => n.FoodId == id && n.Language.Code == "hi").ToList();
                Assert.AreEqual(1, hindi.Count);
                Assert.AreEqual("kadli", hindi[0].Transliteration);
                Assert.IsTrue(hindi[0].IsPrimary);
                Assert.IsTrue(db.FoodNames.Any(n => n.Id == english));
            }
        }

        [TestMethod]
        public void Varieties_AddEditRemove_Independently()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);
            var page = editor.Get("/admin/foods/varieties/" + id);
            Assert.AreEqual(302, editor.PostFrom(page, "/admin/foods/savevariety/" + id, new Dictionary<string, string>
            {
                { "VarietyForm.Name", "Banganapalli" }, { "VarietyForm.Description", "E2E variety" }, { "VarietyForm.SortOrder", "1" }
            }).Status);
            Assert.AreEqual(302, editor.PostFrom(page, "/admin/foods/savevariety/" + id, new Dictionary<string, string>
            {
                { "VarietyForm.Name", "Robusta" }, { "VarietyForm.SortOrder", "2" }
            }).Status);
            var duplicate = editor.PostFrom(page, "/admin/foods/savevariety/" + id, new Dictionary<string, string> { { "VarietyForm.Name", "robusta" }, { "VarietyForm.SortOrder", "3" } });
            StringAssert.Contains(FieldError(duplicate.Body, "VarietyForm.Name"), "already has a variety");

            int first, second;
            using (var db = new FitLife360DbContext())
            {
                first = db.FoodVarieties.Single(v => v.FoodId == id && v.Name == "Banganapalli").Id;
                second = db.FoodVarieties.Single(v => v.FoodId == id && v.Name == "Robusta").Id;
            }

            Assert.AreEqual(302, editor.PostFrom(page, "/admin/foods/savevariety/" + id, new Dictionary<string, string>
            {
                { "VarietyForm.VarietyId", first.ToString() }, { "VarietyForm.Name", "Banganapalli (Andhra)" }, { "VarietyForm.SortOrder", "5" }
            }).Status);
            Assert.AreEqual(302, editor.PostFrom(page, "/admin/foods/removevariety/" + id + "?varietyId=" + second).Status);

            var list = editor.Get("/admin/foods/varieties/" + id);
            StringAssert.Contains(list.Body, "Banganapalli (Andhra)");
            Assert.IsFalse(list.Body.Contains("Robusta"));
        }

        // ------------------------------------------------------------------ images

        [TestMethod]
        public void Images_UploadServeEditPrimaryDelete()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);

            var first = Upload(editor, id, TestImages.JpegWithExif(800, 600, 1));
            Assert.AreEqual(302, first.Status, "jpg upload");
            var second = Upload(editor, id, TestImages.Png(640, 480), "leaf.png", "image/png", ImageFields("E2E banana leaf", primary: true));
            Assert.AreEqual(302, second.Status, "png upload");

            var images = ImagesOf(id);
            Assert.AreEqual(2, images.Count);
            Assert.IsFalse(images[0].IsPrimary);
            Assert.IsTrue(images[1].IsPrimary);
            StringAssert.Matches(images[0].FilePath, new Regex("^Uploads/foods/fruits/[0-9a-f]{32}\\.jpg$"));
            StringAssert.Matches(images[1].FilePath, new Regex("^Uploads/foods/fruits/[0-9a-f]{32}\\.png$"));

            // Served as static images with nosniff; stored file has no EXIF camera data.
            var served = editor.GetWithHeaders("/" + images[0].FilePath);
            Assert.AreEqual(200, served.Status);
            Assert.AreEqual("image/jpeg", served.ContentType);
            Assert.AreEqual("nosniff", served.NoSniff);
            Assert.IsFalse(TestImages.Contains(File.ReadAllBytes(Path.Combine(SiteRoot, images[0].FilePath.Replace('/', '\\'))), "ZqSecretCamera"));

            var gallery = editor.Get("/admin/foods/images/" + id);
            StringAssert.Contains(gallery.Body, "Images (2 of 10)");
            StringAssert.Contains(gallery.Body, "/" + images[1].FilePath);

            // Edit details with an "Other" licence.
            var editPage = editor.Get("/admin/foods/images/" + id + "?edit=" + images[0].Id);
            StringAssert.Contains(editPage.Body, "Edit image details");
            var fields = ImageFields("E2E bananas on a plate", "E2E grower", "Other");
            fields["ImageForm.ImageId"] = images[0].Id.ToString();
            var missingOther = editor.PostFrom(editPage, "/admin/foods/saveimage/" + id, fields);
            StringAssert.Contains(FieldError(missingOther.Body, "ImageForm.LicenseOther"), "Describe the licence");
            fields["ImageForm.LicenseOther"] = "Used with written permission";
            Assert.AreEqual(302, editor.PostFrom(editPage, "/admin/foods/saveimage/" + id, fields).Status);

            // Primary switch, then delete the primary: the other becomes primary and its file is removed.
            Assert.AreEqual(302, editor.PostFrom(gallery, "/admin/foods/makeprimaryimage/" + id + "?imageId=" + images[0].Id).Status);
            Assert.AreEqual(302, editor.PostFrom(gallery, "/admin/foods/deleteimage/" + id + "?imageId=" + images[0].Id).Status);

            var after = ImagesOf(id);
            Assert.AreEqual(1, after.Count);
            Assert.IsTrue(after[0].IsPrimary);
            Assert.IsFalse(FileOnSite(images[0].FilePath), "deleted image file removed");
            Assert.AreEqual(404, editor.Get("/" + images[0].FilePath).Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsTrue(db.FoodAuditLog.Any(a => a.FoodId == id && a.Action == FoodAuditAction.ImageUpdated && a.Details.Contains("Other: Used with written permission")));
            }

            var list = editor.Get("/admin/foods?q=" + Uri.EscapeDataString(Prefix + " Banana " + _key));
            StringAssert.Contains(list.Body, "1 · primary set");
        }

        [TestMethod]
        public void Images_InvalidUploadsAreRejected_AndNothingIsStored()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);
            var before = Directory.GetFiles(Path.Combine(SiteRoot, "Uploads", "foods", "fruits")).Length;

            var noCredit = Upload(editor, id, TestImages.Jpeg(), fields: ImageFields(credit: "", license: ""));
            Assert.AreEqual(200, noCredit.Status);
            StringAssert.Contains(FieldError(noCredit.Body, "ImageForm.Credit"), "Credit is required");
            StringAssert.Contains(FieldError(noCredit.Body, "ImageForm.License"), "Licence is required");
            Assert.IsFalse(noCredit.Body.Contains("Please fix the problems below"), "no empty summary box when only field errors exist");

            // A bad file AND missing details are reported together, in one round.
            var both = Upload(editor, id, TestImages.WebPHeader(), "photo.jpg", "image/jpeg", ImageFields(credit: ""));
            StringAssert.Contains(FieldError(both.Body, "ImageForm.Image"), "WebP");
            StringAssert.Contains(FieldError(both.Body, "ImageForm.Credit"), "Credit is required");

            StringAssert.Contains(FieldError(Upload(editor, id, TestImages.WebPHeader(), "photo.jpg", "image/jpeg").Body, "ImageForm.Image"), "WebP");
            StringAssert.Contains(FieldError(Upload(editor, id, Encoding.ASCII.GetBytes("<% Response.Write(1) %>"), "shell.jpg").Body, "ImageForm.Image"), "not a JPG or PNG");
            StringAssert.Contains(FieldError(Upload(editor, id, TestImages.Jpeg(), "photo.aspx", "image/jpeg").Body, "ImageForm.Image"), "Only JPG and PNG");
            StringAssert.Contains(FieldError(Upload(editor, id, TestImages.Png(399, 300), "small.png", "image/png").Body, "ImageForm.Image"), "400 x 300");
            var big = new byte[FoodImageRulesMaxBytes + 10];
            big[0] = 0xFF; big[1] = 0xD8; big[2] = 0xFF;
            StringAssert.Contains(FieldError(Upload(editor, id, big).Body, "ImageForm.Image"), "larger than 2 MB");
            StringAssert.Contains(FieldError(Upload(editor, id, null, null, null).Body, "ImageForm.Image"), "Choose an image file");

            Assert.AreEqual(0, ImagesOf(id).Count);
            Assert.AreEqual(before, Directory.GetFiles(Path.Combine(SiteRoot, "Uploads", "foods", "fruits")).Length, "no file written");
        }

        [TestMethod]
        public void CategoryChange_MovesImageFiles_ToTheNewFolder()
        {
            var editor = As(RoleNames.FoodEditor);
            var id = CreateFood(editor);
            Assert.AreEqual(302, Upload(editor, id, TestImages.Jpeg()).Status);
            var oldPath = ImagesOf(id).Single().FilePath;

            var page = editor.Get("/admin/foods/edit/" + id);
            var version = System.Net.WebUtility.HtmlDecode(Regex.Match(page.Body, "name=\"Overview.RowVersion\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value);
            var saved = editor.PostFrom(page, "/admin/foods/edit/" + id, new Dictionary<string, string>
            {
                { "Overview.Name", Prefix + " Banana " + _key },
                { "Overview.CategoryId", CategoryId("vegetables").ToString() },
                { "Overview.Description", "E2E test description." },
                { "Overview.RowVersion", version }
            });
            Assert.AreEqual(302, saved.Status);

            var newPath = ImagesOf(id).Single().FilePath;
            StringAssert.StartsWith(newPath, "Uploads/foods/vegetables/");
            Assert.IsTrue(FileOnSite(newPath), "new file exists");
            Assert.IsFalse(FileOnSite(oldPath), "old file removed");
            Assert.AreEqual(200, editor.Get("/" + newPath).Status);
            Assert.AreEqual(404, editor.Get("/" + oldPath).Status);
            StringAssert.Contains(editor.Get("/admin/foods/edit/" + id).Body, "Images moved");
        }

        [TestMethod]
        public void UploadsFolder_ServesOnlyJpgAndPng_AndNeverExecutesCode()
        {
            var folder = Path.Combine(SiteRoot, "Uploads", "foods", "fruits");
            var name = "zqe2e-" + _key;
            var planted = new Dictionary<string, string>
            {
                { name + ".aspx", "<%@ Page Language=\"C#\" %><% Response.Write(\"EXECUTED\"); %>" },
                { name + ".html", "<script>alert(1)</script>" },
                { name + ".svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>" },
                { name + ".config", "<configuration/>" },
                { name + ".cshtml", "@{ }EXECUTED" },
                { name + ".js", "alert(1)" }
            };
            foreach (var file in planted)
            {
                var physical = Path.Combine(folder, file.Key);
                File.WriteAllText(physical, file.Value);
                _strayFiles.Add("Uploads/foods/fruits/" + file.Key);
            }

            var browser = new TestBrowser(BaseUrl);
            var jpg = Path.Combine(folder, name + ".jpg");
            File.WriteAllBytes(jpg, TestImages.Jpeg(400, 300));
            _strayFiles.Add("Uploads/foods/fruits/" + name + ".jpg");
            var image = browser.GetWithHeaders("/Uploads/foods/fruits/" + name + ".jpg");
            Assert.AreEqual(200, image.Status);
            Assert.AreEqual("image/jpeg", image.ContentType);

            // Sent together: IIS Express can hold each refused connection open for about 20 seconds.
            var blocked = planted.Keys.Select(file => new[] { "GET", "/Uploads/foods/fruits/" + file })
                .Concat(new[]
                {
                    new[] { "GET", "/Uploads/foods/fruits/" },
                    new[] { "GET", "/Uploads/web.config" },
                    new[] { "POST", "/Uploads/foods/fruits/" + name + ".jpg" }
                }).ToList();
            System.Net.ServicePointManager.FindServicePoint(new Uri(BaseUrl)).ConnectionLimit = blocked.Count;
            System.Threading.Tasks.Task.WaitAll(blocked
                .Select(b => System.Threading.Tasks.Task.Factory.StartNew(
                    () => AssertBlocked(new TestBrowser(BaseUrl), b[0], b[1]),
                    System.Threading.Tasks.TaskCreationOptions.LongRunning))
                .ToArray());
        }

        /// <summary>
        /// Request filtering refuses the request: IIS answers 404.x, and IIS Express on some machines
        /// drops the connection instead (it does so site-wide, e.g. for /web.config). Either way nothing is served.
        /// </summary>
        private static void AssertBlocked(TestBrowser browser, string method, string path)
        {
            TestResponse r;
            try
            {
                r = method == "POST" ? browser.Post(path, new Dictionary<string, string> { { "x", "1" } }) : browser.Get(path);
            }
            catch (System.Net.WebException)
            {
                return; // connection refused/reset by the server: not served
            }

            Assert.IsTrue(r.Status == 404 || r.Status == 405, method + " " + path + " must be blocked, got " + r.Status);
            Assert.IsFalse(r.Body.Contains("EXECUTED") || r.Body.Contains("<script>alert"), path + " content must never be returned");
        }

        [TestMethod]
        public void Archive_MakesFoodReadOnly_AndRestoreReopensIt()
        {
            var admin = As(RoleNames.Admin);
            var id = CreateFood(admin);
            var overview = admin.Get("/admin/foods/edit/" + id);
            StringAssert.Contains(overview.Body, "Archive (delete)");

            Assert.AreEqual(302, admin.PostFrom(overview, "/admin/foods/archive/" + id).Status);
            var archived = admin.Get("/admin/foods/images/" + id);
            StringAssert.Contains(archived.Body, "archived");
            StringAssert.Contains(archived.Body, "Restore as draft");

            var upload = Upload(admin, id, TestImages.Jpeg());
            Assert.AreEqual(200, upload.Status);
            StringAssert.Contains(upload.Body, "Restore the food first");
            Assert.AreEqual(0, ImagesOf(id).Count);

            Assert.AreEqual(302, admin.PostFrom(archived, "/admin/foods/restore/" + id).Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.AreEqual(FoodStatus.Draft, db.Foods.Single(f => f.Id == id).Status);
            }

            var all = admin.Get("/admin/foods?status=Archived");
            Assert.IsFalse(all.Body.Contains(Prefix + " Banana " + _key));
        }

        private const int FoodImageRulesMaxBytes = FitLife360.Core.Foods.FoodImageRules.MaxBytes;

        private static int Lang(string code)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Languages.Single(l => l.Code == code).Id;
            }
        }
    }
}
