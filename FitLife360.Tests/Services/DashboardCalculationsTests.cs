using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Services.Admin;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class DashboardCalculationsTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

        [DataTestMethod]
        [DataRow(7, 7)]
        [DataRow(30, 30)]
        [DataRow(90, 90)]
        [DataRow(1, 30)]
        [DataRow(365, 30)]
        [DataRow(-5, 30)]
        public void NormalizeRange_AllowsOnly7_30_90(int requested, int expected)
        {
            Assert.AreEqual(expected, DashboardCalculations.NormalizeRange(requested));
        }

        [TestMethod]
        public void NormalizeRange_NullDefaultsTo30()
        {
            Assert.AreEqual(30, DashboardCalculations.NormalizeRange(null));
        }

        [TestMethod]
        public void DetermineStatus_InactiveWinsOverLockout()
        {
            Assert.AreEqual(AccountStatus.Inactive,
                DashboardCalculations.DetermineStatus(false, true, Now.AddMinutes(10), Now));
        }

        [TestMethod]
        public void DetermineStatus_LockedOutOnlyWhenEnabledAndInFuture()
        {
            Assert.AreEqual(AccountStatus.LockedOut, DashboardCalculations.DetermineStatus(true, true, Now.AddMinutes(1), Now));
            Assert.AreEqual(AccountStatus.Active, DashboardCalculations.DetermineStatus(true, true, Now.AddMinutes(-1), Now));
            Assert.AreEqual(AccountStatus.Active, DashboardCalculations.DetermineStatus(true, false, Now.AddMinutes(10), Now));
            Assert.AreEqual(AccountStatus.Active, DashboardCalculations.DetermineStatus(true, true, null, Now));
        }

        [TestMethod]
        public void Percent_HandlesZeroTotalAndRounds()
        {
            Assert.AreEqual(0, DashboardCalculations.Percent(5, 0));
            Assert.AreEqual(0, DashboardCalculations.Percent(0, 10));
            Assert.AreEqual(33, DashboardCalculations.Percent(1, 3));
            Assert.AreEqual(67, DashboardCalculations.Percent(2, 3));
            Assert.AreEqual(100, DashboardCalculations.Percent(4, 4));
        }

        [TestMethod]
        public void DescribeChange_NeverInventsPercentWithoutBaseline()
        {
            Assert.AreEqual("No sign-ups in either period", DashboardCalculations.DescribeChange(0, 0));
            Assert.AreEqual("None in the previous 7 days", DashboardCalculations.DescribeChange(5, 0));
            Assert.IsFalse(DashboardCalculations.DescribeChange(5, 0).Contains("%"));
        }

        [TestMethod]
        public void DescribeChange_ReportsSignedPercent()
        {
            Assert.AreEqual("+50% vs. previous 7 days", DashboardCalculations.DescribeChange(6, 4));
            Assert.AreEqual("−25% vs. previous 7 days", DashboardCalculations.DescribeChange(3, 4));
            Assert.AreEqual("No change vs. previous 7 days", DashboardCalculations.DescribeChange(4, 4));
        }

        [TestMethod]
        public void FillDailySeries_IsContinuousOldestFirstAndZeroFilled()
        {
            var first = new DateTime(2026, 11, 1);
            var counts = new Dictionary<DateTime, int>
            {
                { new DateTime(2026, 11, 1), 2 },
                { new DateTime(2026, 11, 3), 5 },
                { new DateTime(2026, 10, 31), 99 } // outside range: must be ignored
            };

            var series = DashboardCalculations.FillDailySeries(counts, first, 4);

            Assert.AreEqual(4, series.Count);
            CollectionAssert.AreEqual(new[] { 2, 0, 5, 0 }, series.Select(p => p.Count).ToArray());
            Assert.AreEqual(first, series[0].DateUtc);
            Assert.AreEqual(first.AddDays(3), series[3].DateUtc);
        }

        [DataTestMethod]
        [DataRow("Jane Doe", "JD")]
        [DataRow("jane  van  doe", "JD")]
        [DataRow("Cher", "C")]
        [DataRow("", "?")]
        [DataRow(null, "?")]
        public void Initials_UsesFirstAndLastName(string name, string expected)
        {
            Assert.AreEqual(expected, DashboardCalculations.Initials(name));
        }
    }
}
