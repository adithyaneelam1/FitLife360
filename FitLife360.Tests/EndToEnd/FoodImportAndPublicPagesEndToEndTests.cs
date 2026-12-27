using System.Collections.Generic;
using FitLife360.Common.Constants;
using FitLife360.Services.Imports;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FitLife360.Tests.EndToEnd.TestEnvironment;

namespace FitLife360.Tests.EndToEnd
{
    /// <summary>The import preview (never confirmed here, so no foods are saved) and the public pages.</summary>
    [TestClass]
    [TestCategory("EndToEnd")]
    public class FoodImportAndPublicPagesEndToEndTests
    {
        private readonly List<string> _emails = new List<string>();

        [TestInitialize]
        public void Initialize() => RequireTestSite();

        [TestCleanup]
        public void Cleanup() => DeleteAccounts(_emails);

        private TestBrowser As(string role)
        {
            var email = NewEmail(role.ToLowerInvariant());
            _emails.Add(email);
            return SignIn(email, CreateAccount(email, role));
        }

        [TestMethod]
        public void ImportPreview_IsAdminOnly_AndPostNeedsAntiForgeryToken()
        {
            Assert.AreEqual(302, new TestBrowser(BaseUrl).Get("/admin/foodimport").Status);
            Assert.AreEqual(403, As(RoleNames.FoodEditor).Get("/admin/foodimport").Status);

            var admin = As(RoleNames.Admin);
            var page = admin.Get("/admin/foodimport");
            Assert.AreEqual(200, page.Status);
            // The food data file is optional; this build and the test site are made from the same folder.
            var data = FoodImportDataset.LoadEmbedded();
            StringAssert.Contains(page.Body, data == null ? "No starter food data" : data.Foods[0].EnglishName);
            StringAssert.Contains(page.Body, data == null ? "docs/food-data.md" : "Nothing is saved until you confirm");
            StringAssert.Contains(admin.Get("/admin/foods").Body, "Import starter foods");
            Assert.AreEqual(400, admin.Post("/admin/foodimport/import", new Dictionary<string, string>()).Status);
        }

        [TestMethod]
        public void PublicFoodPages_Work_AndFiltersAreKept()
        {
            var browser = new TestBrowser(BaseUrl);
            foreach (var path in new[] { "/", "/foods/categories?language=te", "/foods/category/fruits", "/foods/compare", "/foods?Page=2147483647" })
            {
                Assert.AreEqual(200, browser.Get(path).Status, path);
            }

            Assert.AreEqual(404, browser.Get("/foods/details/missing").Status);
            var filtered = browser.Get("/foods?CategorySlug=fruits&MinProtein=1.5&Sort=1").Body;
            StringAssert.Contains(filtered, "value=\"1.5\"");
            StringAssert.Contains(filtered, "<option value=\"fruits\" selected=\"selected\">");
        }

        [TestMethod]
        public void Calculators_ValidateAndShowResults()
        {
            var browser = new TestBrowser(BaseUrl);
            var page = browser.Get("/calculators");
            var valid = new Dictionary<string, string> { { "Sex", "Male" }, { "Age", "30" }, { "HeightCm", "175" }, { "WeightKg", "70" }, { "Activity", "Moderate" } };
            var result = browser.PostFrom(page, "/calculators", valid);
            Assert.AreEqual(200, result.Status);
            StringAssert.Contains(result.Body, "2560 kcal");

            valid["Age"] = "12";
            var invalid = browser.PostFrom(page, "/calculators", valid).Body;
            StringAssert.Contains(invalid, "Age must be between 18 and 100");
            Assert.IsFalse(invalid.Contains("health-results"));
        }
    }
}
