using System;

namespace FitLife360.Services.Wellness
{
    public enum BiologicalSex
    {
        Female = 0,
        Male = 1
    }

    public enum ActivityLevel
    {
        Sedentary = 0,
        Light = 1,
        Moderate = 2,
        VeryActive = 3
    }

    public sealed class HealthEstimate
    {
        public decimal Bmi { get; set; }

        public string BmiCategory { get; set; }

        public decimal HealthyWeightMinKg { get; set; }

        public decimal HealthyWeightMaxKg { get; set; }

        /// <summary>Resting energy use, kcal per day.</summary>
        public int RestingCalories { get; set; }

        /// <summary>Estimated kcal per day to keep the current weight.</summary>
        public int MaintenanceCalories { get; set; }

        public int ProteinMinGrams { get; set; }

        public int ProteinMaxGrams { get; set; }

        /// <summary>Total water per day, including water in food.</summary>
        public decimal WaterLitres { get; set; }
    }

    /// <summary>General estimates for adults who are not pregnant or breastfeeding. Nothing is stored.</summary>
    public static class HealthCalculations
    {
        public const decimal HealthyBmiMin = 18.5m;
        public const int MinAge = 18, MaxAge = 100;
        public const int MinHeightCm = 120, MaxHeightCm = 230;
        public const int MinWeightKg = 30, MaxWeightKg = 300;

        public static HealthEstimate Estimate(BiologicalSex sex, int age, decimal heightCm, decimal weightKg, ActivityLevel activity)
        {
            Require(age >= MinAge && age <= MaxAge, nameof(age));
            Require(heightCm >= MinHeightCm && heightCm <= MaxHeightCm, nameof(heightCm));
            Require(weightKg >= MinWeightKg && weightKg <= MaxWeightKg, nameof(weightKg));

            var metres = heightCm / 100m;
            var bmi = Bmi(weightKg, heightCm);

            // Mifflin-St Jeor equation.
            var resting = 10m * weightKg + 6.25m * heightCm - 5m * age + (sex == BiologicalSex.Male ? 5m : -161m);

            // 0.83 g/kg is the adult requirement (WHO, ICMR-NIN); active people are commonly advised 1.4-2.0 g/kg (ISSN).
            var active = activity >= ActivityLevel.Moderate;
            return new HealthEstimate
            {
                Bmi = bmi,
                BmiCategory = Category(bmi),
                HealthyWeightMinKg = Math.Round(HealthyBmiMin * metres * metres, 1),
                HealthyWeightMaxKg = Math.Round(24.9m * metres * metres, 1),
                RestingCalories = RoundToTen(resting),
                MaintenanceCalories = RoundToTen(resting * Factor(activity)),
                ProteinMinGrams = (int)Math.Round(weightKg * (active ? 1.4m : 0.83m), MidpointRounding.AwayFromZero),
                ProteinMaxGrams = (int)Math.Round(weightKg * (active ? 2.0m : 1.2m), MidpointRounding.AwayFromZero),

                // EFSA adequate intake for total water in moderate climates.
                WaterLitres = sex == BiologicalSex.Male ? 2.5m : 2.0m
            };
        }

        public static decimal Bmi(decimal weightKg, decimal heightCm)
        {
            var metres = heightCm / 100m;
            return Math.Round(weightKg / (metres * metres), 1, MidpointRounding.AwayFromZero);
        }

        /// <summary>WHO adult categories.</summary>
        public static string Category(decimal bmi)
        {
            if (bmi < HealthyBmiMin)
            {
                return "Underweight";
            }

            return bmi < 25m ? "Healthy range" : bmi < 30m ? "Overweight" : "Obesity range";
        }

        private static decimal Factor(ActivityLevel activity)
        {
            switch (activity)
            {
                case ActivityLevel.Sedentary: return 1.2m;
                case ActivityLevel.Light: return 1.375m;
                case ActivityLevel.Moderate: return 1.55m;
                case ActivityLevel.VeryActive: return 1.725m;
                default: throw new ArgumentOutOfRangeException(nameof(activity));
            }
        }

        private static int RoundToTen(decimal value) => (int)(Math.Round(value / 10m, MidpointRounding.AwayFromZero) * 10m);

        private static void Require(bool valid, string name)
        {
            if (!valid)
            {
                throw new ArgumentOutOfRangeException(name);
            }
        }
    }
}
