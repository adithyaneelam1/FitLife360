using System;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Reference
{
    /// <summary>
    /// A citable source of nutrition data or health information (e.g. IFCT 2017, USDA FoodData Central).
    /// Every nutrition profile must reference one.
    /// </summary>
    public class Source : BaseEntity
    {
        /// <summary>Short unique label used in the UI, e.g. "IFCT 2017".</summary>
        public string ShortName { get; set; }

        public string Title { get; set; }

        public string Authors { get; set; }

        public string Organization { get; set; }

        public SourceType SourceType { get; set; }

        public string Edition { get; set; }

        public int? PublicationYear { get; set; }

        public string Url { get; set; }

        public string Doi { get; set; }

        public DateTime? AccessedOnUtc { get; set; }

        /// <summary>Preference when several profiles exist: 1 = primary (IFCT 2017), 2 = secondary (USDA FDC), …</summary>
        public int Priority { get; set; }

        public bool IsActive { get; set; } = true;

        public string Notes { get; set; }
    }
}
