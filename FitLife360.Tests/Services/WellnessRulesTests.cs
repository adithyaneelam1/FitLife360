using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using FitLife360.Core.Enums;
using FitLife360.Core.Wellness;
using FitLife360.Services.Wellness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class WellnessRulesTests
    {
        private static readonly DateTime Now = new DateTime(2027, 1, 10, 1, 0, 0, DateTimeKind.Utc);

        private static string Errors(object input)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(input, new ValidationContext(input), results, true);
            return string.Join(" | ", results.Select(r => r.ErrorMessage));
        }

        private static YogaClassInput Class() => new YogaClassInput { Title = "Morning", Description = "Text", Style = YogaStyle.Hatha, Difficulty = DifficultyLevel.Beginner, StartsAt = Now, DurationMinutes = 60, Capacity = 10, Price = 0, Location = "1 Test Road" };

        [TestMethod]
        public void IndiaTime_ConvertsBothWaysAcrossMidnight()
        {
            var india = new DateTime(2027, 1, 10, 4, 0, 0);
            var utc = YogaRules.ToUtc(india);
            Assert.AreEqual(new DateTime(2027, 1, 9, 22, 30, 0), utc);
            Assert.AreEqual(DateTimeKind.Utc, utc.Kind);
            Assert.AreEqual(india, YogaRules.ToIndia(utc));
        }

        [TestMethod]
        public void StartError_AllowsOnlyTheNextYear()
        {
            Assert.IsNotNull(YogaRules.StartError(Now, Now));
            Assert.IsNull(YogaRules.StartError(Now.AddMinutes(1), Now));
            Assert.IsNull(YogaRules.StartError(Now.AddDays(365), Now));
            Assert.IsNotNull(YogaRules.StartError(Now.AddDays(366), Now));
        }

        [DataTestMethod]
        [DataRow(YogaClassStatus.Draft, -500, "Draft")]
        [DataRow(YogaClassStatus.Cancelled, -500, "Cancelled")]
        [DataRow(YogaClassStatus.Published, 1, "Published")]
        [DataRow(YogaClassStatus.Published, 0, "In progress")]
        [DataRow(YogaClassStatus.Published, -59, "In progress")]
        [DataRow(YogaClassStatus.Published, -60, "Ended")]
        public void Describe_FollowsTheClock(YogaClassStatus status, int startsInMinutes, string expected)
        {
            Assert.AreEqual(expected, YogaRules.Describe(status, Now.AddMinutes(startsInMinutes), 60, Now));
        }

        [TestMethod]
        public void DescribeBooking_OwnCancellationComesFirst()
        {
            var later = Now.AddDays(1);
            Assert.AreEqual("Booked", YogaRules.DescribeBooking(YogaBookingStatus.Booked, YogaClassStatus.Published, later, 60, Now));
            Assert.AreEqual("Class cancelled", YogaRules.DescribeBooking(YogaBookingStatus.Booked, YogaClassStatus.Cancelled, later, 60, Now));
            Assert.AreEqual("You cancelled", YogaRules.DescribeBooking(YogaBookingStatus.Cancelled, YogaClassStatus.Cancelled, later, 60, Now));
            Assert.AreEqual("Ended", YogaRules.DescribeBooking(YogaBookingStatus.Booked, YogaClassStatus.Published, Now.AddDays(-1), 60, Now));
        }

        [TestMethod]
        public void YogaClassInput_NeedsAPlaceOrAMeetingLink()
        {
            Assert.AreEqual("", Errors(Class()));

            var input = Class();
            input.Location = " ";
            StringAssert.Contains(Errors(input), "Classes in person need an address.");
            input.IsOnline = true;
            StringAssert.Contains(Errors(input), "Online classes need a meeting link.");
            input.MeetingUrl = "javascript:alert(1)";
            Assert.AreNotEqual("", Errors(input));
            input.MeetingUrl = "https://meet.example.test/abc";
            Assert.AreEqual("", Errors(input));

            input.Price = 10.005m;
            StringAssert.Contains(Errors(input), "2 decimal places");
            input.Price = -1;
            input.Capacity = 0;
            input.DurationMinutes = 5;
            StringAssert.Contains(Errors(input), "Price must be between");
            StringAssert.Contains(Errors(input), "Places must be between");
            StringAssert.Contains(Errors(input), "Duration must be between");
        }

        [TestMethod]
        public void WellnessContentInput_ChecksWhatTheTypeNeeds()
        {
            var input = new WellnessContentInput { Type = WellnessContentType.Article, Title = "T", Summary = "S", Body = "B" };
            StringAssert.Contains(Errors(input), "Articles must name their sources.");
            input.Sources = "WHO";
            Assert.AreEqual("", Errors(input));

            input.Type = WellnessContentType.Meditation;
            StringAssert.Contains(Errors(input), "Meditations need a length.");
            input.DurationMinutes = 10;
            Assert.AreEqual("", Errors(input));

            input.Type = WellnessContentType.Breathing;
            StringAssert.Contains(Errors(input), "Breathing exercises need");
            input.InhaleSeconds = 4;
            input.ExhaleSeconds = 6;
            input.Rounds = 10;
            Assert.AreEqual("", Errors(input));
            input.ExhaleSeconds = 21;
            StringAssert.Contains(Errors(input), "Breathe out must be between");
        }
    }
}
