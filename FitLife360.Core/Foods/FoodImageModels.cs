using System.Collections.Generic;

namespace FitLife360.Core.Foods
{
    /// <summary>Approved image rules (Phase 2, Step 4).</summary>
    public static class FoodImageRules
    {
        public const int MaxBytes = 2 * 1024 * 1024;
        public const int MinLongSide = 400;
        public const int MinShortSide = 300;
        public const int MaxSide = 4000;
        public const int MaxImagesPerFood = 10;

        public const string LicenseOther = "Other";

        /// <summary>Approved licence options (Other requires a description).</summary>
        public static readonly IReadOnlyList<string> Licenses = new[]
        {
            "Owned by FitLife360",
            "CC0 / Public Domain",
            "CC BY 4.0",
            "CC BY-SA 4.0",
            LicenseOther
        };

        public const int MaxLicenseOtherLength = 140;

        /// <summary>Stored licence text: the option itself, or "Other: {description}".</summary>
        public static string ComposeLicense(string license, string otherDescription)
        {
            return license == LicenseOther ? LicenseOther + ": " + (otherDescription ?? string.Empty).Trim() : license;
        }

        /// <summary>Splits a stored licence back into the option and the "Other" description (for editing).</summary>
        public static void SplitLicense(string stored, out string license, out string otherDescription)
        {
            otherDescription = null;
            license = stored;
            if (stored == null)
            {
                return;
            }

            foreach (var option in Licenses)
            {
                if (option != LicenseOther && stored == option)
                {
                    return;
                }
            }

            license = LicenseOther;
            otherDescription = stored.StartsWith(LicenseOther + ":", System.StringComparison.Ordinal)
                ? stored.Substring(LicenseOther.Length + 1).Trim()
                : stored;
        }
    }

    /// <summary>Descriptive details every image must carry (credit and licence are required).</summary>
    public class FoodImageDetailsInput
    {
        public string AltText { get; set; }

        public string Credit { get; set; }

        /// <summary>One of FoodImageRules.Licenses.</summary>
        public string License { get; set; }

        /// <summary>Required when License is "Other".</summary>
        public string LicenseOther { get; set; }

        public string SourceUrl { get; set; }
    }

    public class FoodImageUploadInput : FoodImageDetailsInput
    {
        public byte[] Content { get; set; }

        public string FileName { get; set; }

        public bool MakePrimary { get; set; }
    }

    /// <summary>A validated, re-encoded image ready to store.</summary>
    public class ProcessedImage
    {
        public byte[] Content { get; set; }

        /// <summary>".jpg" or ".png".</summary>
        public string Extension { get; set; }

        public string ContentType { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }
    }
}
