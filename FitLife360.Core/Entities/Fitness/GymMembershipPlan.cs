using System.Collections.Generic;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>What a gym sells: a named duration and price.</summary>
    public class GymMembershipPlan : BaseEntity
    {
        public int GymId { get; set; }

        public virtual Gym Gym { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public int DurationMonths { get; set; }

        /// <summary>Indian rupees.</summary>
        public decimal Price { get; set; }

        /// <summary>Plans with memberships are deactivated, never deleted.</summary>
        public bool IsActive { get; set; } = true;

        public byte[] RowVersion { get; set; }

        public virtual ICollection<GymMembership> Memberships { get; set; } = new List<GymMembership>();
    }
}
