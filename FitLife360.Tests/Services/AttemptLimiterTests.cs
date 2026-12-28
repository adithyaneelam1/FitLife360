using System;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Services.Accounts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class AttemptLimiterTests
    {
        private DateTime _now;
        private AttemptLimiter _limiter;

        [TestInitialize]
        public void Start()
        {
            _now = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);
            _limiter = new AttemptLimiter(new AttemptLimits(), () => _now);
        }

        private int AllowedSignIns(int tries, Func<int, string> account, Func<int, string> address, string device = null)
        {
            return Enumerable.Range(0, tries).Count(i => _limiter.SignIn(account(i), address(i), device).Allowed);
        }

        [TestMethod]
        public void OneAddress_GetsFiveGuessesForOneAccount()
        {
            Assert.AreEqual(5, AllowedSignIns(50, i => "anna", i => "a"));
            Assert.IsTrue(_limiter.SignIn("anna", "b", null).Allowed, "one address alone can't block the account for others");
            Assert.IsTrue(_limiter.SignIn("ben", "a", null).Allowed);
        }

        [TestMethod]
        public void ChangingTheAddress_GivesNoMoreThanTenGuesses()
        {
            Assert.AreEqual(10, AllowedSignIns(500, i => "anna", i => "address" + i));
        }

        [TestMethod]
        public void ChangingTheAccount_GivesNoMoreThanTwentyGuesses()
        {
            Assert.AreEqual(20, AllowedSignIns(500, i => "account" + i, i => "a"));
        }

        [TestMethod]
        public void ChangingBoth_MakesTheLimitForEachAddressStricter()
        {
            Assert.AreEqual(300, AllowedSignIns(300, i => "account" + i, i => "address" + i));
            Assert.AreEqual(5, AllowedSignIns(50, i => "other" + i, i => "a"));
        }

        [TestMethod]
        public void KnownBrowser_GetsIn_WhileStrangersHaveUsedUpTheAccount()
        {
            AllowedSignIns(500, i => "anna", i => "address" + i);
            Assert.IsFalse(_limiter.SignIn("anna", "home", null).Allowed);
            Assert.IsTrue(_limiter.SignIn("anna", "home", "browser").Allowed);
            Assert.AreEqual(4, AllowedSignIns(50, i => "anna", i => "home", "browser"), "a known browser has a limit too");
        }

        [TestMethod]
        public void Refusal_EndsByItself_AndMoreAttemptsDoNotMakeItLonger()
        {
            AllowedSignIns(5, i => "anna", i => "a");
            _now = _now.AddMinutes(14);
            var refused = _limiter.SignIn("anna", "a", null);
            Assert.AreEqual(TimeSpan.FromMinutes(1), refused.RetryAfter);
            AllowedSignIns(100, i => "anna", i => "a");
            _now = _now.AddMinutes(1);
            Assert.IsTrue(_limiter.SignIn("anna", "a", null).Allowed);
        }

        [TestMethod]
        public void Success_TakesBackOnlyItself()
        {
            for (var i = 0; i < 100; i++)
            {
                _limiter.SignIn("anna", "a", null).Succeeded(); // normal use is never limited
            }

            // Signing in to an own account between the guesses must not give more of them.
            var guesses = 0;
            for (var i = 0; i < 100; i++)
            {
                guesses += _limiter.SignIn("victim" + i, "a", null).Allowed ? 1 : 0;
                _limiter.SignIn("own", "a", null).Succeeded();
            }

            Assert.AreEqual(20, guesses);
        }

        [TestMethod]
        public void AttemptsAtTheSameMoment_AreAllCounted()
        {
            var allowed = 0;
            Parallel.For(0, 200, i =>
            {
                if (_limiter.SignIn("anna", "a", null).Allowed)
                {
                    System.Threading.Interlocked.Increment(ref allowed);
                }
            });
            Assert.AreEqual(5, allowed);
        }

        [TestMethod]
        public void SignUps_AreLimitedForEachAddress_ForOneHour()
        {
            Assert.AreEqual(10, Enumerable.Range(0, 50).Count(i => _limiter.SignUp("a").Allowed));
            Assert.IsTrue(_limiter.SignUp("b").Allowed);
            _now = _now.AddHours(1);
            Assert.IsTrue(_limiter.SignUp("a").Allowed);

            // Many addresses: each one gets fewer.
            for (var i = 0; i < 200; i++)
            {
                _limiter.SignUp("address" + i);
            }

            Assert.AreEqual(2, Enumerable.Range(0, 50).Count(i => _limiter.SignUp("c").Allowed));
        }

        [TestMethod]
        public void EachReachedLimit_IsReportedOnce()
        {
            AllowedSignIns(5, i => "anna", i => "a");
            Assert.AreEqual("account+address", _limiter.SignIn("anna", "a", null).NewlyReached);
            Assert.IsNull(_limiter.SignIn("anna", "a", null).NewlyReached);
        }

        [TestMethod]
        public void WrongSettings_KeepTheDefaults()
        {
            foreach (var value in new[] { null, "", "0", "-1", "off" })
            {
                var limits = AttemptLimits.Read(key => value);
                Assert.AreEqual(20, limits.PerAddress);
                Assert.AreEqual(10, limits.SignUpsPerAddress);
            }

            Assert.AreEqual(50, AttemptLimits.Read(key => "50").PerAddress);
        }
    }
}
