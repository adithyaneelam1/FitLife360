using System;
using System.IO;
using FitLife360.Services.Setup;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class AdminSetupTokenStoreTests
    {
        private string _directory;

        [TestInitialize]
        public void CreateTempDirectory()
        {
            _directory = Path.Combine(Path.GetTempPath(), "FitLife360Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TestCleanup]
        public void DeleteTempDirectory()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private string ReadToken(AdminSetupTokenStore store)
        {
            return File.ReadAllText(store.TokenFilePath).Trim();
        }

        [TestMethod]
        public void EnsureToken_CreatesLongRandomToken()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();

            var token = ReadToken(store);
            Assert.AreEqual(43, token.Length, "256-bit token, URL-safe Base64 without padding.");
            StringAssert.Matches(token, new System.Text.RegularExpressions.Regex("^[A-Za-z0-9_-]+$"));
        }

        [TestMethod]
        public void EnsureToken_IsStableUntilExpiry()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();
            var first = ReadToken(store);

            store.EnsureToken();

            Assert.AreEqual(first, ReadToken(store));
        }

        [TestMethod]
        public void TokensAreUniquePerStore()
        {
            var a = new AdminSetupTokenStore(_directory);
            a.EnsureToken();
            var tokenA = ReadToken(a);

            var otherDir = Path.Combine(_directory, "other");
            var b = new AdminSetupTokenStore(otherDir);
            b.EnsureToken();

            Assert.AreNotEqual(tokenA, ReadToken(b));
        }

        [TestMethod]
        public void Validate_AcceptsCorrectToken_IgnoringSurroundingWhitespace()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();

            Assert.IsTrue(store.Validate("  " + ReadToken(store) + "\r\n"));
        }

        [TestMethod]
        public void Validate_RejectsWrongEmptyOrPrefixToken()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();
            var token = ReadToken(store);

            Assert.IsFalse(store.Validate(null));
            Assert.IsFalse(store.Validate(""));
            Assert.IsFalse(store.Validate("not-the-token"));
            Assert.IsFalse(store.Validate(token.Substring(0, token.Length - 1)));
            Assert.IsFalse(store.Validate(token + "x"));
        }

        [TestMethod]
        public void Validate_RejectsWhenNoTokenIssued()
        {
            var store = new AdminSetupTokenStore(_directory);
            Assert.IsFalse(store.Validate("anything"));
        }

        [TestMethod]
        public void Validate_RejectsExpiredToken_AndEnsureTokenReplacesIt()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();
            var original = ReadToken(store);

            var later = new AdminSetupTokenStore(_directory, () => DateTime.UtcNow.AddHours(25));
            Assert.IsFalse(later.Validate(original), "Expired token must be rejected.");

            later.EnsureToken();
            var replacement = ReadToken(later);
            Assert.AreNotEqual(original, replacement);
        }

        [TestMethod]
        public void Complete_DeletesTokenAndPermanentlyDisablesSetup()
        {
            var store = new AdminSetupTokenStore(_directory);
            store.EnsureToken();
            var token = ReadToken(store);

            store.Complete();

            Assert.IsTrue(store.IsCompleted);
            Assert.IsFalse(File.Exists(store.TokenFilePath), "Token file must be deleted.");
            Assert.IsFalse(store.Validate(token), "Old token must not work after completion.");

            store.EnsureToken();
            Assert.IsFalse(File.Exists(store.TokenFilePath), "No new token may be issued after completion.");
        }
    }
}
