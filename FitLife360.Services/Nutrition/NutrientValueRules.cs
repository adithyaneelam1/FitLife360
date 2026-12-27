namespace FitLife360.Services.Nutrition
{
    /// <summary>
    /// Plausibility checks on an entered amount (per 100 g). These only reject impossible input
    /// (negative, more than 100 g in 100 g, over 3 decimals); they never alter or estimate values.
    /// </summary>
    public static class NutrientValueRules
    {
        public const int MaxDecimals = 3;

        /// <summary>Returns an error message, or null when the amount is acceptable.</summary>
        public static string Validate(string nutrientName, string unit, decimal amount)
        {
            if (amount < 0)
            {
                return nutrientName + " cannot be negative.";
            }

            if (decimal.Round(amount, MaxDecimals) != amount)
            {
                return nutrientName + " can have at most " + MaxDecimals + " decimal places (enter the value exactly as the source states it).";
            }

            var max = MaxPer100Grams(unit);
            if (max.HasValue && amount > max.Value)
            {
                return nutrientName + " cannot exceed " + max.Value.ToString("0.###") + " " + unit + " per 100 g.";
            }

            return null;
        }

        /// <summary>Physical upper bound per 100 g: 100 g of anything; ~900 kcal for pure fat (1000 allows rounding).</summary>
        public static decimal? MaxPer100Grams(string unit)
        {
            switch (unit)
            {
                case "g":
                    return 100m;
                case "mg":
                    return 100000m;
                case "µg":
                    return 100000000m;
                case "kcal":
                    return 1000m;
                default:
                    return null;
            }
        }
    }
}
