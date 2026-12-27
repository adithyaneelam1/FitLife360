using System.Collections.Generic;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Wellness;
using FitLife360.Core.Wellness;

namespace FitLife360.Web.Models
{
    public class YogaIndexViewModel
    {
        public YogaClassCriteria Criteria { get; set; }

        public PagedResult<YogaClassRow> Results { get; set; }
    }

    public class InstructorsViewModel
    {
        public string Query { get; set; }

        public PagedResult<InstructorRow> Results { get; set; }
    }

    public class ManagedClassesViewModel
    {
        public bool CanCreate { get; set; }

        public PagedResult<YogaClassRow> Results { get; set; }
    }

    public class YogaClassEditorViewModel
    {
        /// <summary>Null when a new class is added.</summary>
        public YogaClass Class { get; set; }

        public string RowVersion { get; set; }

        /// <summary>False once the class was cancelled or a published class has started.</summary>
        public bool CanChange { get; set; }

        public YogaClassInput Input { get; set; }

        public IReadOnlyList<ParticipantRow> Participants { get; set; }
    }

    /// <summary>A list of wellness items, for the public library and the Admin page.</summary>
    public class WellnessIndexViewModel
    {
        public WellnessCriteria Criteria { get; set; }

        public PagedResult<WellnessContent> Results { get; set; }
    }

    public class WellnessFormViewModel
    {
        /// <summary>Null when a new item is added.</summary>
        public WellnessContent Content { get; set; }

        public WellnessContentInput Input { get; set; }
    }
}
