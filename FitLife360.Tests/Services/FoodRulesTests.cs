using System.Collections.Generic;
using System.Linq;
using FitLife360.Common.Constants;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Nutrition;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;
using FitLife360.Core.Security;
using FitLife360.Services.Common;
using FitLife360.Services.Foods;
using FitLife360.Services.Nutrition;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class FoodPublishingRulesTests
    {
        private static FoodPublishingSnapshot Complete()
        {
            return new FoodPublishingSnapshot
            {
                Status = FoodStatus.Draft,
                CategoryActive = true,
                HasEnglishName = true,
                HasTeluguName = true,
                HasHindiName = true,
                HasDescription = true,
                HasCreditedPrimaryImage = true,
                HasVerifiedPrimaryProfile = true,
                ReferenceCount = 1,
                UncitedHealthNotes = 0
            };
        }

        private static string[] FailedKeys(FoodPublishingSnapshot s)
        {
            return FoodPublishingRules.Evaluate(s).Where(c => !c.Passed).Select(c => c.Key).ToArray();
        }

        [TestMethod]
        public void CompleteFood_CanBePublished()
        {
            Assert.IsTrue(FoodPublishingRules.CanPublish(FoodPublishingRules.Evaluate(Complete())));
        }

        [TestMethod]
        public void EachMissingRequirement_BlocksPublishing_WithItsOwnCheck()
        {
            var s = Complete(); s.HasVerifiedPrimaryProfile = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.NutritionKey }, FailedKeys(s));

            s = Complete(); s.HasTeluguName = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.NamesKey }, FailedKeys(s));

            s = Complete(); s.HasHindiName = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.NamesKey }, FailedKeys(s));

            s = Complete(); s.HasCreditedPrimaryImage = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.ImageKey }, FailedKeys(s));

            s = Complete(); s.ReferenceCount = 0;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.ReferencesKey }, FailedKeys(s));

            s = Complete(); s.UncitedHealthNotes = 1;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.CitationsKey }, FailedKeys(s));

            s = Complete(); s.HasDescription = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.DescriptionKey }, FailedKeys(s));

            s = Complete(); s.CategoryActive = false;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.CategoryKey }, FailedKeys(s));

            s = Complete(); s.Status = FoodStatus.Archived;
            CollectionAssert.AreEqual(new[] { FoodPublishingRules.NotArchivedKey }, FailedKeys(s));
        }
    }

    [TestClass]
    public class VerificationRulesTests
    {
        private static readonly Actor Admin1 = new Actor("admin-1", "Admin One", new[] { RoleNames.Admin });
        private static readonly Actor Admin2 = new Actor("admin-2", "Admin Two", new[] { RoleNames.Admin });
        private static readonly Actor Editor = new Actor("editor-1", "Editor", new[] { RoleNames.FoodEditor });

        private static NutritionProfileHistoryEntry H(NutritionProfileAction action, string user)
        {
            return new NutritionProfileHistoryEntry { Action = action, UserId = user };
        }

        [TestMethod]
        public void Contributors_IncludeCreatorEditorsAndResetters_ButNotReviewers()
        {
            var history = new[]
            {
                H(NutritionProfileAction.Created, "editor-1"),
                H(NutritionProfileAction.Verified, "admin-1"),
                H(NutritionProfileAction.VerificationReset, "editor-2"),
                H(NutritionProfileAction.Edited, "admin-2"),
                H(NutritionProfileAction.Rejected, "admin-3")
            };

            var set = VerificationRules.Contributors("editor-1", "admin-2", history);

            CollectionAssert.AreEquivalent(new[] { "editor-1", "editor-2", "admin-2" }, set.ToArray());
        }

        [TestMethod]
        public void FoodEditor_CannotVerify_EvenOthersEntries()
        {
            var result = VerificationRules.CanVerify(Editor, VerificationStatus.Unverified, new HashSet<string> { "someone-else" }, 3);
            Assert.AreEqual(OperationErrorKind.Forbidden, result.ErrorKind);
        }

        [TestMethod]
        public void Admin_WhoEnteredOrEdited_CannotVerify()
        {
            var contributors = new HashSet<string> { "admin-1" };
            var result = VerificationRules.CanVerify(Admin1, VerificationStatus.Unverified, contributors, 3);
            Assert.AreEqual(OperationErrorKind.Forbidden, result.ErrorKind);
            Assert.AreEqual(VerificationRules.ContributorMessage, result.Errors.Single());
        }

        [TestMethod]
        public void DifferentAdmin_CanVerify()
        {
            Assert.IsTrue(VerificationRules.CanVerify(Admin2, VerificationStatus.Unverified, new HashSet<string> { "admin-1", "editor-1" }, 3).Succeeded);
        }

        [TestMethod]
        public void CannotVerify_AlreadyVerified_Rejected_OrEmpty()
        {
            var none = new HashSet<string>();
            Assert.AreEqual(OperationErrorKind.Conflict, VerificationRules.CanVerify(Admin2, VerificationStatus.Verified, none, 3).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Conflict, VerificationRules.CanVerify(Admin2, VerificationStatus.Rejected, none, 3).ErrorKind);
            Assert.AreEqual(OperationErrorKind.Validation, VerificationRules.CanVerify(Admin2, VerificationStatus.Unverified, none, 0).ErrorKind);
        }

        [TestMethod]
        public void Reject_RequiresDifferentAdmin_AndANote()
        {
            var contributors = new HashSet<string> { "admin-1" };
            Assert.AreEqual(OperationErrorKind.Forbidden, VerificationRules.CanReject(Admin1, VerificationStatus.Unverified, contributors, "x").ErrorKind);
            Assert.AreEqual(OperationErrorKind.Validation, VerificationRules.CanReject(Admin2, VerificationStatus.Unverified, contributors, "  ").ErrorKind);
            Assert.IsTrue(VerificationRules.CanReject(Admin2, VerificationStatus.Unverified, contributors, "Protein differs from source table").Succeeded);
        }
    }

    [TestClass]
    public class NutrientValueRulesTests
    {
        [TestMethod]
        public void AcceptsValidAmounts_IncludingZeroAndBoundaries()
        {
            Assert.IsNull(NutrientValueRules.Validate("Protein", "g", 0m));
            Assert.IsNull(NutrientValueRules.Validate("Protein", "g", 100m));
            Assert.IsNull(NutrientValueRules.Validate("Protein", "g", 0.001m));
            Assert.IsNull(NutrientValueRules.Validate("Energy", "kcal", 1000m));
            Assert.IsNull(NutrientValueRules.Validate("Folate", "µg", 12345.678m));
        }

        [TestMethod]
        public void RejectsNegative_TooPrecise_AndPhysicallyImpossible()
        {
            Assert.IsNotNull(NutrientValueRules.Validate("Protein", "g", -0.1m));
            Assert.IsNotNull(NutrientValueRules.Validate("Protein", "g", 1.2345m));
            Assert.IsNotNull(NutrientValueRules.Validate("Protein", "g", 100.001m));
            Assert.IsNotNull(NutrientValueRules.Validate("Energy", "kcal", 1000.5m));
            Assert.IsNotNull(NutrientValueRules.Validate("Iron", "mg", 100000.001m));
        }
    }

    [TestClass]
    public class FoodSearchRulesTests
    {
        [TestMethod]
        public void Normalize_CleansQuery_AndClampsPaging()
        {
            var c = FoodSearchRules.Normalize(new FoodSearchCriteria { Query = "  green   gram  ", Page = 0, PageSize = 500, CategorySlug = " Fruits " });
            Assert.AreEqual("green gram", c.Query);
            Assert.AreEqual("fruits", c.CategorySlug);
            Assert.AreEqual(1, c.Page);
            Assert.AreEqual(FoodSearchRules.MaxPageSize, c.PageSize);

            Assert.IsNull(FoodSearchRules.Normalize(new FoodSearchCriteria { Query = "   " }).Query);
            Assert.AreEqual(FoodSearchRules.MaxQueryLength, FoodSearchRules.Normalize(new FoodSearchCriteria { Query = new string('a', 300) }).Query.Length);
            Assert.AreEqual(FoodSearchRules.MaxPage, FoodSearchRules.Normalize(new FoodSearchCriteria { Page = int.MaxValue }).Page);
            Assert.AreEqual(FoodSearchRules.DefaultPageSize, FoodSearchRules.Normalize(new FoodSearchCriteria { PageSize = 0 }).PageSize);
            Assert.AreEqual(FoodSearchSort.NameAscending, FoodSearchRules.Normalize(new FoodSearchCriteria { Sort = (FoodSearchSort)99 }).Sort);
        }

        [TestMethod]
        public void Normalize_SwapsReversedRanges_AndIgnoresNegatives()
        {
            var c = FoodSearchRules.Normalize(new FoodSearchCriteria { MinProtein = 20, MaxProtein = 5, MinCalories = -1, MaxCalories = 300 });
            Assert.AreEqual(5m, c.MinProtein);
            Assert.AreEqual(20m, c.MaxProtein);
            Assert.IsNull(c.MinCalories);
            Assert.AreEqual(300m, c.MaxCalories);
        }

        [TestMethod]
        public void Higher_NeverComparesMissingValues()
        {
            Assert.AreEqual(ComparisonWinner.First, FoodSearchRules.Higher(2m, 1m));
            Assert.AreEqual(ComparisonWinner.Second, FoodSearchRules.Higher(1m, 2m));
            Assert.AreEqual(ComparisonWinner.Equal, FoodSearchRules.Higher(1m, 1m));
            Assert.AreEqual(ComparisonWinner.None, FoodSearchRules.Higher(null, 1m));
            Assert.AreEqual(ComparisonWinner.None, FoodSearchRules.Higher(1m, null));
            Assert.AreEqual(ComparisonWinner.None, FoodSearchRules.Higher(0m, null), "Missing is not zero.");
        }
    }

    [TestClass]
    public class TextAndSlugTests
    {
        [TestMethod]
        public void FoldForSearch_StripsLatinDiacritics_ButKeepsIndicScriptsIntact()
        {
            Assert.AreEqual("kela", TextNormalizer.FoldForSearch("  Kelā "));
            Assert.AreEqual("aratipandu", TextNormalizer.FoldForSearch("Araṭipaṇḍu"));
            Assert.AreEqual("అరటిపండు", TextNormalizer.FoldForSearch("అరటిపండు"));
            Assert.AreEqual("केला", TextNormalizer.FoldForSearch("केला"));
            Assert.IsNull(TextNormalizer.FoldForSearch("   "));
        }

        [TestMethod]
        public void SlugGenerator_ProducesUrlSafeSlugs()
        {
            Assert.AreEqual("dry-fruits-nuts", SlugGenerator.Generate("Dry Fruits & Nuts"));
            Assert.AreEqual("kela-banana", SlugGenerator.Generate("Kelā (Banana)"));
            Assert.AreEqual("food", SlugGenerator.Generate("అరటిపండు"));
            Assert.IsTrue(SlugGenerator.Generate(new string('a', 400)).Length <= SlugGenerator.MaxLength);
            Assert.AreEqual("banana-2", SlugGenerator.WithSuffix("banana", 2));
            Assert.IsTrue(SlugGenerator.WithSuffix(new string('a', SlugGenerator.MaxLength), 12).Length <= SlugGenerator.MaxLength);
        }

        [TestMethod]
        public void Actor_RolesAreCaseInsensitive_AndDeriveCapabilities()
        {
            var editor = new Actor("u1", "Editor", new[] { "foodeditor" });
            Assert.IsTrue(editor.IsFoodEditor);
            Assert.IsTrue(editor.CanEditFoodContent);
            Assert.IsFalse(editor.IsAdmin);

            var member = new Actor("u2", null, new[] { RoleNames.Member, RoleNames.Trainer });
            Assert.IsFalse(member.CanEditFoodContent);
            Assert.AreEqual("u2", member.DisplayName);
        }
    }
}
