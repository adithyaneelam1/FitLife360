using System;
using FitLife360.Services.Wellness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Services
{
    [TestClass]
    public class HealthCalculationsTests
    {
        [TestMethod]
        public void Estimate_MatchesWorkedExamples()
        {
            var man = HealthCalculations.Estimate(BiologicalSex.Male, 30, 175m, 70m, ActivityLevel.Moderate);
            Assert.AreEqual(22.9m, man.Bmi);
            Assert.AreEqual("Healthy range", man.BmiCategory);
            Assert.AreEqual(1650, man.RestingCalories); // 700 + 1093.75 - 150 + 5 = 1648.75
            Assert.AreEqual(2560, man.MaintenanceCalories); // x 1.55 = 2555.6
            Assert.AreEqual(98, man.ProteinMinGrams);
            Assert.AreEqual(140, man.ProteinMaxGrams);
            Assert.AreEqual(2.5m, man.WaterLitres);

            var woman = HealthCalculations.Estimate(BiologicalSex.Female, 40, 160m, 60m, ActivityLevel.Sedentary);
            Assert.AreEqual(1240, woman.RestingCalories); // 600 + 1000 - 200 - 161 = 1239
            Assert.AreEqual(1490, woman.MaintenanceCalories); // x 1.2 = 1486.8
            Assert.AreEqual(50, woman.ProteinMinGrams);
        }

        [TestMethod]
        public void Category_UsesWhoBoundaries()
        {
            Assert.AreEqual("Underweight", HealthCalculations.Category(18.4m));
            Assert.AreEqual("Healthy range", HealthCalculations.Category(18.5m));
            Assert.AreEqual("Overweight", HealthCalculations.Category(25m));
            Assert.AreEqual("Obesity range", HealthCalculations.Category(30m));
        }

        [TestMethod]
        public void Estimate_RejectsChildrenAndImpossibleInput()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealthCalculations.Estimate(BiologicalSex.Male, 17, 175m, 70m, ActivityLevel.Light));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => HealthCalculations.Estimate(BiologicalSex.Male, 30, 0m, 70m, ActivityLevel.Light));
        }
    }
}
