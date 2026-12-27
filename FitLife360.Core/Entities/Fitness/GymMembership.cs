using System;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>A member's request for, or period on, a gym's plan. The gym is reached through the plan.</summary>
    public class GymMembership : BaseEntity
    {
        public int GymMembershipPlanId { get; set; }

        public virtual GymMembershipPlan Plan { get; set; }

        /// <summary>AspNetUsers.Id (no FK).</summary>
        public string MemberUserId { get; set; }

        public MembershipStatus Status { get; set; } = MembershipStatus.Requested;

        /// <summary>Set when the gym activates the membership.</summary>
        public DateTime? StartsOn { get; set; }

        public DateTime? EndsOn { get; set; }

        /// <summary>The plan's price when requested; later price changes do not affect it.</summary>
        public decimal AgreedPrice { get; set; }

        public string Note { get; set; }

        public byte[] RowVersion { get; set; }
    }
}
