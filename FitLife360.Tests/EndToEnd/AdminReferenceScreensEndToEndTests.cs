using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FitLife360.Common.Constants;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;
using FitLife360.Data;
using FitLife360.Services.Foods;
using FitLife360.Services.Nutrition;
using FitLife360.Services.Reference;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>
    /// End-to-end tests of the Sources and Categories admin screens on the TEST site (FitLife360_Test).
    /// Each test creates temporary e2e-…@example.test accounts (Admin / FoodEditor / Member) and
    /// "ZqE2E…" data, and removes all of it afterwards. Seeded data (IFCT 2017, USDA FDC, the 8
    /// categories) is only read, never changed.
    /// </summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class AdminReferenceScreensEndToEndTests
    {
        private const string Prefix = "ZqE2E";

        private readonly List<string> _emails = new List<string>();
        private string _key;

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
                const string foods = "SELECT Id FROM dbo.Foods WHERE Name LIKE 'ZqE2E%'";
                const string profiles = "SELECT Id FROM dbo.NutritionProfiles WHERE FoodId IN (" + foods + ")";
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.NutrientValues WHERE NutritionProfileId IN (" + profiles + ")");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.NutritionProfileHistory WHERE NutritionProfileId IN (" + profiles + ")");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.NutritionProfiles WHERE FoodId IN (" + foods + ")");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.FoodAuditLog WHERE FoodId IN (" + foods + ")");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.Foods WHERE Name LIKE 'ZqE2E%'");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.Sources WHERE ShortName LIKE 'ZqE2E%'");
                db.Database.ExecuteSqlCommand("DELETE FROM dbo.FoodCategories WHERE Name LIKE 'ZqE2E%'");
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

        private static int IdFrom(string location)
        {
            var match = Regex.Match(location ?? string.Empty, @"/details/(\d+)", RegexOptions.IgnoreCase);
            Assert.IsTrue(match.Success, "Expected a redirect to a details page, got: " + location);
            return int.Parse(match.Groups[1].Value);
        }

        private static string FieldError(string html, string field)
        {
            var match = Regex.Match(html, "data-valmsg-for=\"" + field + "\"[^>]*>([^<]*)<");
            return match.Success ? match.Groups[1].Value : string.Empty;
        }

        private static Dictionary<string, string> SourceFields(string shortName, string title = "E2E test source", string url = "https://example.test/source")
        {
            return new Dictionary<string, string>
            {
                { "ShortName", shortName },
                { "Title", title },
                { "SourceType", "Other" },
                { "Priority", "50" },
                { "Url", url }
            };
        }

        private static int SourceId(string shortName)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.Sources.Where(s => s.ShortName == shortName).Select(s => s.Id).Single();
            }
        }

        private static int CategoryId(string slug)
        {
            using (var db = new FitLife360DbContext())
            {
                return db.FoodCategories.Where(c => c.Slug == slug).Select(c => c.Id).Single();
            }
        }

        /// <summary>Creates a test food (and optionally a nutrition profile citing a source) through the real services.</summary>
        private void CreateFoodUsing(int categoryId, int? citedSourceId = null)
        {
            var editor = new Actor("e2e-service-editor", "E2E Service Editor", new[] { RoleNames.FoodEditor });
            using (var db = new FitLife360DbContext())
            {
                var food = new FoodService(db).CreateAsync(new FoodInput { CategoryId = categoryId, Name = Prefix + " Food " + _key }, editor).Result;
                Assert.IsTrue(food.Succeeded, food.ToString());
                if (citedSourceId.HasValue)
                {
                    var energy = db.Nutrients.Single(n => n.Code == "ENERGY").Id;
                    var profile = new NutritionProfileService(db).CreateAsync(food.Value, new NutritionProfileInput
                    {
                        SourceId = citedSourceId.Value,
                        SourceReference = "E2E-1",
                        Values = new Dictionary<int, decimal?> { { energy, 1m } }   // arbitrary TEST number
                    }, editor).Result;
                    Assert.IsTrue(profile.Succeeded, profile.ToString());
                }
            }
        }

        // ------------------------------------------------------------------ access control

        [TestMethod]
        public void Anonymous_IsSentToLogin()
        {
            var anonymous = new TestBrowser(BaseUrl);
            foreach (var path in new[] { "/admin/sources", "/admin/sources/create", "/admin/categories", "/admin/categories/create" })
            {
                var response = anonymous.Get(path);
                Assert.AreEqual(302, response.Status, path);
                StringAssert.Contains(response.Location, "/Account/Login", path);
            }
        }

        [TestMethod]
        public void Member_IsForbidden()
        {
            var member = As();
            foreach (var path in new[] { "/admin/sources", "/admin/categories", "/admin/sources/details/" + SourceId("IFCT 2017") })
            {
                var response = member.Get(path);
                Assert.AreEqual(403, response.Status, path);
                StringAssert.Contains(response.Body, "Access denied");
            }
        }

        [TestMethod]
        public void FoodEditor_CanAddAndEditSources_ButNotDeactivateDelete_OrManageCategories()
        {
            var editor = As(RoleNames.FoodEditor);
            var ifct = SourceId("IFCT 2017");

            var list = editor.Get("/admin/sources");
            Assert.AreEqual(200, list.Status);
            StringAssert.Contains(list.Body, "IFCT 2017");
            Assert.AreEqual(403, editor.Get("/admin").Status, "Dashboard stays Admin-only.");

            // Categories are readable but not writable for Food Editors.
            StringAssert.Contains(list.Body, "href=\"/admin/categories\"", "Categories link is shown to Food Editors (read-only).");
            var categories = editor.Get("/admin/categories");
            Assert.AreEqual(200, categories.Status);
            StringAssert.Contains(categories.Body, "Uploads/foods/fruits/");
            Assert.IsFalse(categories.Body.Contains("Add category"), "Food Editors cannot add categories.");
            Assert.IsFalse(categories.Body.Contains("View &amp; edit"), "The list is read-only for Food Editors.");

            var categoryDetails = editor.Get("/admin/categories/details/" + CategoryId("fruits"));
            Assert.AreEqual(200, categoryDetails.Status);
            Assert.IsFalse(categoryDetails.Body.Contains("Save details"), "No edit form for Food Editors.");
            Assert.IsFalse(categoryDetails.Body.Contains("data-bs-target=\"#confirmDeactivate\""), "No deactivate dialog for Food Editors.");
            Assert.AreEqual(403, editor.Get("/admin/categories/create").Status);

            var fruits = CategoryId("fruits");
            Assert.AreEqual(403, editor.PostFrom(categoryDetails, "/admin/categories/edit/" + fruits,
                new Dictionary<string, string> { { "Name", Prefix + " Hack " + _key }, { "SortOrder", "99" } }).Status);
            int telugu;
            using (var db = new FitLife360DbContext())
            {
                telugu = db.Languages.Single(l => l.Code == "te").Id;
                Assert.AreEqual("Fruits", db.FoodCategories.Single(c => c.Id == fruits).Name, "Category data must be unchanged.");
            }

            Assert.AreEqual(403, editor.PostFrom(categoryDetails, "/admin/categories/savetranslation/" + fruits,
                new Dictionary<string, string> { { "languageId", telugu.ToString() }, { "name", "పరీక్ష" } }).Status);
            Assert.AreEqual(403, editor.PostFrom(categoryDetails, "/admin/categories/deactivate/" + fruits).Status);
            Assert.AreEqual(403, editor.PostFrom(categoryDetails, "/admin/categories/delete/" + fruits).Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsTrue(db.FoodCategories.Single(c => c.Id == fruits).IsActive, "Fruits must remain active.");
                Assert.IsFalse(db.FoodCategoryTranslations.Any(t => t.FoodCategoryId == fruits && t.Name == "పరీక్ష"));
            }

            // Add + edit sources
            var form = editor.Get("/admin/sources/create");
            var shortName = Prefix + " Ed " + _key;
            var created = editor.PostFrom(form, "/admin/sources/create", SourceFields(shortName));
            var id = IdFrom(created.Location);
            var details = editor.Follow(created);
            StringAssert.Contains(details.Body, "was added");
            StringAssert.Contains(details.Body, "Only Admins can deactivate or delete sources.");

            var edit = editor.Get("/admin/sources/edit/" + id);
            var saved = editor.PostFrom(edit, "/admin/sources/edit/" + id, SourceFields(shortName, "Edited by editor"));
            StringAssert.Contains(editor.Follow(saved).Body, "Edited by editor");

            // Admin-only actions are refused (and change nothing).
            Assert.AreEqual(403, editor.PostFrom(details, "/admin/sources/deactivate/" + ifct).Status);
            Assert.AreEqual(403, editor.PostFrom(details, "/admin/sources/delete/" + id).Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsTrue(db.Sources.Single(s => s.Id == ifct).IsActive, "IFCT 2017 must remain active.");
                Assert.IsTrue(db.Sources.Any(s => s.Id == id), "Editor's source must not be deleted.");
            }
        }

        // ------------------------------------------------------------------ sources

        [TestMethod]
        public void Sources_ListSearchAndFilter()
        {
            var admin = As(RoleNames.Admin);

            var all = admin.Get("/admin/sources");
            Assert.AreEqual(200, all.Status);
            StringAssert.Contains(all.Body, "IFCT 2017");
            StringAssert.Contains(all.Body, "USDA FDC");
            StringAssert.Contains(all.Body, "Food encyclopedia");

            var search = admin.Get("/admin/sources?q=Indian");
            StringAssert.Contains(search.Body, "IFCT 2017");
            Assert.IsFalse(search.Body.Contains("USDA FDC"));

            var byType = admin.Get("/admin/sources?type=GovernmentDatabase");
            StringAssert.Contains(byType.Body, "USDA FDC");
            Assert.IsFalse(byType.Body.Contains("IFCT 2017"));

            var none = admin.Get("/admin/sources?q=" + Prefix + "nothing" + _key);
            StringAssert.Contains(none.Body, "No sources match your search.");
        }

        [TestMethod]
        public void Sources_ValidationErrors_AreShownNextToFields()
        {
            var admin = As(RoleNames.Admin);
            var form = admin.Get("/admin/sources/create");

            var duplicate = admin.PostFrom(form, "/admin/sources/create", SourceFields("IFCT 2017"));
            Assert.AreEqual(200, duplicate.Status);
            Assert.AreEqual("A source with this short name already exists.", FieldError(duplicate.Body, "ShortName"));
            StringAssert.Contains(duplicate.Body, "Please fix the problems below");

            var badUrl = admin.PostFrom(form, "/admin/sources/create", SourceFields(Prefix + " Url " + _key, url: "nin.res.in"));
            Assert.AreEqual("URL must be a full http(s) address.", FieldError(badUrl.Body, "Url"));

            var missing = admin.PostFrom(form, "/admin/sources/create", new Dictionary<string, string> { { "Priority", "500" } });
            StringAssert.Contains(FieldError(missing.Body, "ShortName"), "required");
            StringAssert.Contains(FieldError(missing.Body, "Title"), "required");
            Assert.AreEqual("Choose a source type.", FieldError(missing.Body, "SourceType"));
            Assert.AreEqual("Priority must be between 1 (highest) and 100.", FieldError(missing.Body, "Priority"));

            using (var db = new FitLife360DbContext())
            {
                Assert.AreEqual(2, db.Sources.Count(s => !s.ShortName.StartsWith(Prefix)), "Nothing may be saved from invalid forms.");
            }
        }

        [TestMethod]
        public void Sources_Admin_AddEditDeactivateReactivateDelete()
        {
            var admin = As(RoleNames.Admin);
            var shortName = Prefix + " Src " + _key;

            var created = admin.PostFrom(admin.Get("/admin/sources/create"), "/admin/sources/create", SourceFields(shortName));
            var id = IdFrom(created.Location);
            var details = admin.Follow(created);
            StringAssert.Contains(details.Body, "Citation details");
            StringAssert.Contains(details.Body, "Not cited anywhere, so it can be deleted permanently.");

            var edited = admin.PostFrom(admin.Get("/admin/sources/edit/" + id), "/admin/sources/edit/" + id, SourceFields(shortName, "Renamed title"));
            StringAssert.Contains(admin.Follow(edited).Body, "Renamed title");

            details = admin.Get("/admin/sources/details/" + id);
            admin.PostFrom(details, "/admin/sources/deactivate/" + id);
            Assert.IsTrue(admin.Get("/admin/sources?status=Inactive").Body.Contains(shortName), "Deactivated source listed as inactive.");
            Assert.IsFalse(admin.Get("/admin/sources").Body.Contains(shortName), "Hidden from the default (active) list.");

            details = admin.Get("/admin/sources/details/" + id);
            admin.PostFrom(details, "/admin/sources/activate/" + id);
            Assert.IsTrue(admin.Get("/admin/sources").Body.Contains(shortName));

            details = admin.Get("/admin/sources/details/" + id);
            var deleted = admin.PostFrom(details, "/admin/sources/delete/" + id);
            Assert.AreEqual(302, deleted.Status);
            StringAssert.Contains(admin.Follow(deleted).Body, "was deleted");
            Assert.AreEqual(404, admin.Get("/admin/sources/details/" + id).Status);
        }

        [TestMethod]
        public void Sources_CitedSource_CannotBeDeleted()
        {
            var admin = As(RoleNames.Admin);
            var shortName = Prefix + " Cited " + _key;
            var id = IdFrom(admin.PostFrom(admin.Get("/admin/sources/create"), "/admin/sources/create", SourceFields(shortName)).Location);
            CreateFoodUsing(CategoryId("fruits"), id);

            var details = admin.Get("/admin/sources/details/" + id);
            StringAssert.Contains(details.Body, "This source is cited, so it can only be deactivated.");

            var attempt = admin.PostFrom(details, "/admin/sources/delete/" + id);
            StringAssert.Contains(admin.Follow(attempt).Body, "cannot be deleted. Deactivate it instead.");
            using (var db = new FitLife360DbContext())
            {
                Assert.IsTrue(db.Sources.Any(s => s.Id == id));
            }
        }

        [TestMethod]
        public void Sources_Paging_20PerPage()
        {
            using (var db = new FitLife360DbContext())
            {
                var service = new SourceService(db);
                var admin = new Actor("e2e-service-admin", "E2E", new[] { RoleNames.Admin });
                for (var i = 1; i <= 21; i++)
                {
                    Assert.IsTrue(service.CreateAsync(new SourceInput { ShortName = Prefix + " Page " + _key + " " + i.ToString("00"), Title = "Paging", SourceType = SourceType.Other, Priority = 90 }, admin).Result.Succeeded);
                }
            }

            var browser = As(RoleNames.Admin);
            var first = browser.Get("/admin/sources?q=" + Uri.EscapeDataString(Prefix + " Page " + _key));
            StringAssert.Contains(first.Body, "Showing 1–20 of 21 sources");
            StringAssert.Contains(first.Body, "page=2");
            var second = browser.Get("/admin/sources?q=" + Uri.EscapeDataString(Prefix + " Page " + _key) + "&page=2");
            StringAssert.Contains(second.Body, "Showing 21–21 of 21 sources");
        }

        [TestMethod]
        public void Forms_WithoutAntiForgeryToken_AreRejected()
        {
            var admin = As(RoleNames.Admin);
            var response = admin.Post("/admin/sources/create", SourceFields(Prefix + " Csrf " + _key));
            Assert.AreEqual(400, response.Status);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsFalse(db.Sources.Any(s => s.ShortName.StartsWith(Prefix + " Csrf")));
            }
        }

        // ------------------------------------------------------------------ categories

        [TestMethod]
        public void Categories_ListShowsSeededCategories_AndSearch()
        {
            var admin = As(RoleNames.Admin);
            var list = admin.Get("/admin/categories");
            Assert.AreEqual(200, list.Status);
            foreach (var folder in new[] { "fruits", "vegetables", "nuts", "grains", "dairy", "meat-seafood", "protein-foods", "beverages" })
            {
                StringAssert.Contains(list.Body, "Uploads/foods/" + folder + "/");
            }

            StringAssert.Contains(list.Body, "missing");
            var search = admin.Get("/admin/categories?q=Dairy");
            StringAssert.Contains(search.Body, "Dairy Products");
            Assert.IsFalse(search.Body.Contains("Beverages"));
        }

        [TestMethod]
        public void Categories_ValidationErrors()
        {
            var admin = As(RoleNames.Admin);
            var form = admin.Get("/admin/categories/create");

            var folderTaken = admin.PostFrom(form, "/admin/categories/create", new Dictionary<string, string> { { "Name", Prefix + " Nuts " + _key }, { "ImageFolder", "nuts" }, { "SortOrder", "9" } });
            Assert.AreEqual("Another category already uses this image folder.", FieldError(folderTaken.Body, "ImageFolder"));

            var badSlug = admin.PostFrom(form, "/admin/categories/create", new Dictionary<string, string> { { "Name", Prefix + " Bad " + _key }, { "Slug", "Bad Slug!" }, { "SortOrder", "9" } });
            Assert.AreEqual("Use lowercase letters, numbers and single hyphens only.", FieldError(badSlug.Body, "Slug"));

            var nameTaken = admin.PostFrom(form, "/admin/categories/create", new Dictionary<string, string> { { "Name", "Fruits" }, { "Slug", Prefix.ToLowerInvariant() + "-fruits-" + _key }, { "SortOrder", "9" } });
            Assert.AreEqual("A category with this name already exists.", FieldError(nameTaken.Body, "Name"));

            using (var db = new FitLife360DbContext())
            {
                Assert.AreEqual(8, db.FoodCategories.Count(), "Nothing may be saved from invalid forms.");
            }
        }

        [TestMethod]
        public void Categories_Admin_CreateEditTranslateDeactivateDelete()
        {
            var admin = As(RoleNames.Admin);
            var name = Prefix + " Cat " + _key;

            var created = admin.PostFrom(admin.Get("/admin/categories/create"), "/admin/categories/create",
                new Dictionary<string, string> { { "Name", name }, { "Description", "E2E" }, { "SortOrder", "50" } });
            var id = IdFrom(created.Location);
            var details = admin.Follow(created);
            StringAssert.Contains(details.Body, "was created");
            StringAssert.Contains(details.Body, "Uploads/foods/zqe2e-cat-" + _key + "/");
            StringAssert.Contains(details.Body, "No foods use this category, so it can be deleted permanently.");

            var edited = admin.PostFrom(details, "/admin/categories/edit/" + id, new Dictionary<string, string> { { "Name", name + " edited" }, { "SortOrder", "51" } });
            StringAssert.Contains(admin.Follow(edited).Body, name + " edited");

            int telugu;
            using (var db = new FitLife360DbContext())
            {
                telugu = db.Languages.Single(l => l.Code == "te").Id;
            }

            details = admin.Get("/admin/categories/details/" + id);
            admin.PostFrom(details, "/admin/categories/savetranslation/" + id, new Dictionary<string, string> { { "languageId", telugu.ToString() }, { "name", "పరీక్ష" } });
            StringAssert.Contains(admin.Get("/admin/categories?q=" + Uri.EscapeDataString(name)).Body, "పరీక్ష");

            details = admin.Get("/admin/categories/details/" + id);
            admin.PostFrom(details, "/admin/categories/removetranslation/" + id, new Dictionary<string, string> { { "languageId", telugu.ToString() } });
            Assert.IsFalse(admin.Get("/admin/categories/details/" + id).Body.Contains("value=\"పరీక్ష\""));

            details = admin.Get("/admin/categories/details/" + id);
            StringAssert.Contains(details.Body, "data-bs-target=\"#confirmDeactivate\"", "Deactivation is confirmed in a dialog.");
            admin.PostFrom(details, "/admin/categories/deactivate/" + id);
            StringAssert.Contains(admin.Get("/admin/categories?status=Inactive").Body, name);

            details = admin.Get("/admin/categories/details/" + id);
            admin.PostFrom(details, "/admin/categories/activate/" + id);
            using (var db = new FitLife360DbContext())
            {
                Assert.IsTrue(db.FoodCategories.Single(c => c.Id == id).IsActive, "Reactivated.");
            }

            StringAssert.Contains(admin.Get("/admin/categories?status=Active&q=" + Uri.EscapeDataString(name)).Body, name);

            details = admin.Get("/admin/categories/details/" + id);
            var deleted = admin.PostFrom(details, "/admin/categories/delete/" + id);
            StringAssert.Contains(admin.Follow(deleted).Body, "was deleted permanently");
            Assert.AreEqual(404, admin.Get("/admin/categories/details/" + id).Status);
        }

        [TestMethod]
        public void Categories_Translations_AreOptional_SaveClearAndRemove()
        {
            var admin = As(RoleNames.Admin);
            var id = IdFrom(admin.PostFrom(admin.Get("/admin/categories/create"), "/admin/categories/create",
                new Dictionary<string, string> { { "Name", Prefix + " Tr " + _key }, { "SortOrder", "70" } }).Location);
            int te, hi;
            using (var db = new FitLife360DbContext())
            {
                te = db.Languages.Single(l => l.Code == "te").Id;
                hi = db.Languages.Single(l => l.Code == "hi").Id;
            }

            Func<int> count = () =>
            {
                using (var db = new FitLife360DbContext())
                {
                    return db.FoodCategoryTranslations.Count(t => t.FoodCategoryId == id);
                }
            };
            Func<Dictionary<string, string>, string> save = fields =>
            {
                var page = admin.Get("/admin/categories/details/" + id);
                return admin.Follow(admin.PostFrom(page, "/admin/categories/savetranslation/" + id, fields)).Body;
            };

            // No browser-mandatory validation on the optional translation boxes.
            var details = admin.Get("/admin/categories/details/" + id);
            Assert.IsFalse(Regex.IsMatch(details.Body, "<input[^>]*id=\"tr-(te|hi)\"[^>]*\\brequired\\b"), "Translation inputs must not be 'required'.");
            StringAssert.Contains(details.Body, "(optional)");

            // Empty save with no translation: friendly message, nothing stored, no error.
            var empty = save(new Dictionary<string, string> { { "languageId", te.ToString() }, { "name", "   " } });
            StringAssert.Contains(empty, "Translations are optional, so nothing was changed.");
            // (The page always contains a hidden, empty validation summary; only a visible error flash counts.)
            Assert.IsFalse(empty.Contains("<div class=\"alert alert-danger\" role=\"alert\">"), "No error for an empty optional translation.");
            Assert.IsFalse(empty.Contains("A translated name of up to 100 characters is required."));
            Assert.AreEqual(0, count());

            // Valid values save.
            StringAssert.Contains(save(new Dictionary<string, string> { { "languageId", te.ToString() }, { "name", "పండ్లు" } }), "Translation saved.");
            StringAssert.Contains(save(new Dictionary<string, string> { { "languageId", hi.ToString() }, { "name", "फल" } }), "Translation saved.");
            Assert.AreEqual(2, count());
            var reloaded = admin.Get("/admin/categories/details/" + id).Body;
            StringAssert.Contains(reloaded, "value=\"పండ్లు\"");
            StringAssert.Contains(reloaded, "value=\"फल\"");

            // Too long is still rejected by the service.
            StringAssert.Contains(save(new Dictionary<string, string> { { "languageId", hi.ToString() }, { "name", new string('क', 101) } }), "up to 100 characters");
            Assert.AreEqual(2, count());

            // Clearing an existing translation removes it.
            StringAssert.Contains(save(new Dictionary<string, string> { { "languageId", te.ToString() }, { "name", "" } }), "Telugu name removed.");
            Assert.AreEqual(1, count());

            // The explicit Remove action works too.
            var page2 = admin.Get("/admin/categories/details/" + id);
            StringAssert.Contains(page2.Body, "Remove Hindi name");
            var removed = admin.Follow(admin.PostFrom(page2, "/admin/categories/removetranslation/" + id, new Dictionary<string, string> { { "languageId", hi.ToString() } }));
            StringAssert.Contains(removed.Body, "Translation removed.");
            Assert.AreEqual(0, count());
        }

        [TestMethod]
        public void Categories_InUse_CanOnlyBeDeactivated()
        {
            var admin = As(RoleNames.Admin);
            var name = Prefix + " Used " + _key;
            var id = IdFrom(admin.PostFrom(admin.Get("/admin/categories/create"), "/admin/categories/create",
                new Dictionary<string, string> { { "Name", name }, { "SortOrder", "60" } }).Location);
            CreateFoodUsing(id);

            var details = admin.Get("/admin/categories/details/" + id);
            StringAssert.Contains(details.Body, "Foods use this category, so it can only be deactivated.");
            Assert.IsFalse(details.Body.Contains("id=\"confirmDelete\""), "No delete dialog for categories in use.");

            var attempt = admin.PostFrom(details, "/admin/categories/delete/" + id);
            StringAssert.Contains(admin.Follow(attempt).Body, "cannot be deleted. Deactivate it instead.");

            details = admin.Get("/admin/categories/details/" + id);
            admin.PostFrom(details, "/admin/categories/deactivate/" + id);
            using (var db = new FitLife360DbContext())
            {
                var category = db.FoodCategories.Single(c => c.Id == id);
                Assert.IsFalse(category.IsActive);
            }
        }

        // ------------------------------------------------------------------ layout

        [TestMethod]
        public void AdminNavigation_HasFoodEncyclopediaSection_AndDashboardStillWorks()
        {
            var admin = As(RoleNames.Admin);
            var dashboard = admin.Get("/admin");
            Assert.AreEqual(200, dashboard.Status);
            StringAssert.Contains(dashboard.Body, "Food encyclopedia");
            StringAssert.Contains(dashboard.Body, "href=\"/admin/categories\"");
            StringAssert.Contains(dashboard.Body, "href=\"/admin/sources\"");
            StringAssert.Contains(dashboard.Body, "Total users");

            var sources = admin.Get("/admin/sources");
            StringAssert.Contains(sources.Body, "aria-current=\"page\"");
            StringAssert.Contains(sources.Body, "offcanvas-lg", "Responsive sidebar.");
            StringAssert.Contains(sources.Body, "table-responsive", "Wide tables scroll on phones.");
        }
    }
}
