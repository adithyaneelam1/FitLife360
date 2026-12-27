using FitLife360.Core.Enums;

namespace FitLife360.Core.Foods
{
    /// <summary>Facts about a food needed to decide whether it can be published.</summary>
    public class FoodPublishingSnapshot
    {
        public FoodStatus Status { get; set; }

        public bool CategoryActive { get; set; }

        public bool HasEnglishName { get; set; }

        public bool HasTeluguName { get; set; }

        public bool HasHindiName { get; set; }

        public bool HasDescription { get; set; }

        /// <summary>A primary image with alt text, credit and licence.</summary>
        public bool HasCreditedPrimaryImage { get; set; }

        public bool HasVerifiedPrimaryProfile { get; set; }

        public int ReferenceCount { get; set; }

        public int UncitedHealthNotes { get; set; }
    }

    public class PublishCheck
    {
        public PublishCheck(string key, string label, bool passed)
        {
            Key = key;
            Label = label;
            Passed = passed;
        }

        public string Key { get; }

        public string Label { get; }

        public bool Passed { get; }
    }
}
