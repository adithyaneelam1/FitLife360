using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Services.Fitness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class FitnessRulesTests
    {
        private static readonly DateTime Today = new DateTime(2027, 1, 10);

        private static string Errors(object input)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(input, new ValidationContext(input), results, true);
            return string.Join(" | ", results.Select(r => r.ErrorMessage));
        }

        [DataTestMethod]
        [DataRow("2027-01-10", 1, "2027-02-09")]
        [DataRow("2027-01-31", 1, "2027-02-27")]
        [DataRow("2027-03-01", 12, "2028-02-29")]
        public void EndDate_IsTheLastIncludedDay(string start, int months, string expected)
        {
            Assert.AreEqual(DateTime.Parse(expected), MembershipRules.EndDate(DateTime.Parse(start), months));
        }

        [TestMethod]
        public void StartDate_MustBeTodayToOneYearAhead()
        {
            Assert.IsNull(MembershipRules.StartDateError(Today, Today));
            Assert.IsNull(MembershipRules.StartDateError(Today.AddDays(365), Today));
            Assert.IsNotNull(MembershipRules.StartDateError(null, Today));
            Assert.IsNotNull(MembershipRules.StartDateError(Today.AddDays(-1), Today));
            Assert.IsNotNull(MembershipRules.StartDateError(Today.AddDays(366), Today));
        }

        [TestMethod]
        public void Describe_DerivesExpiryFromTheEndDate()
        {
            Assert.AreEqual("Active", MembershipRules.Describe(MembershipStatus.Active, Today.AddDays(-5), Today, Today));
            Assert.AreEqual("Expired", MembershipRules.Describe(MembershipStatus.Active, Today.AddDays(-5), Today.AddDays(-1), Today));
            Assert.AreEqual("Starts soon", MembershipRules.Describe(MembershipStatus.Active, Today.AddDays(1), Today.AddDays(30), Today));
            Assert.AreEqual("Cancelled", MembershipRules.Describe(MembershipStatus.Cancelled, Today, Today.AddDays(30), Today));
        }

        [DataTestMethod]
        [DataRow(1, 0.0, true)]
        [DataRow(36, 1000000.0, true)]
        [DataRow(1, 999.99, true)]
        [DataRow(1, 999.999, false)]
        [DataRow(1, -1.0, false)]
        [DataRow(1, 1000000.01, false)]
        [DataRow(0, 100.0, false)]
        [DataRow(37, 100.0, false)]
        public void MembershipPlan_ValidatesDurationAndPrice(int months, double price, bool valid)
        {
            Assert.AreEqual(valid, Errors(new MembershipPlanInput { Name = "Plan", DurationMonths = months, Price = (decimal)price }) == string.Empty);
        }

        [TestMethod]
        public void MembershipPlan_RequiresPriceAndDuration()
        {
            var errors = Errors(new MembershipPlanInput { Name = "Plan" });
            StringAssert.Contains(errors, "Duration");
            StringAssert.Contains(errors, "Price");
        }

        [DataTestMethod]
        [DataRow("https://example.test", "500001", "+91 98765 43210", true)]
        [DataRow(null, null, null, true)]
        [DataRow("javascript:alert(1)", null, null, false)]
        [DataRow("ftp://example.test", null, null, false)]
        [DataRow(null, "5000", null, false)]
        [DataRow(null, null, "call me", false)]
        public void Gym_ValidatesContactDetails(string url, string pin, string phone, bool valid)
        {
            var input = new GymInput { Name = "Gym", AddressLine = "1 Road", City = "Pune", State = "Maharashtra", WebsiteUrl = url, PostalCode = pin, Phone = phone };
            Assert.AreEqual(valid, Errors(input) == string.Empty, Errors(input));
        }

        [DataTestMethod]
        [DataRow("8-12", null, true)]
        [DataRow("10", null, true)]
        [DataRow(null, 30, true)]
        [DataRow(null, null, false)]
        [DataRow("10", 30, false)]
        [DataRow("many", null, false)]
        public void PlanExercise_NeedsEitherRepsOrTime(string reps, int? seconds, bool valid)
        {
            var input = new PlanExerciseInput { ExerciseId = 1, DayNumber = 1, Sets = 3, Reps = reps, DurationSeconds = seconds };
            Assert.AreEqual(valid, Errors(input) == string.Empty, Errors(input));
        }
    }
}
