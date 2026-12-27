using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>A gym listing registered by its owner; public only when Approved.</summary>
    public class Gym : BaseEntity
    {
        /// <summary>AspNetUsers.Id (no FK, like the other user ids in the domain tables).</summary>
        public string OwnerUserId { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string Description { get; set; }

        public string AddressLine { get; set; }

        public string City { get; set; }

        public string State { get; set; }

        public string PostalCode { get; set; }

        public string Phone { get; set; }

        public string Email { get; set; }

        public string WebsiteUrl { get; set; }

        public string OpeningHours { get; set; }

        public ListingStatus Status { get; set; } = ListingStatus.Pending;

        /// <summary>Reason shown to the owner when rejected or suspended.</summary>
        public string ReviewNote { get; set; }

        public string ReviewedByUserId { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        public byte[] RowVersion { get; set; }

        public virtual ICollection<GymMembershipPlan> MembershipPlans { get; set; } = new List<GymMembershipPlan>();

        public virtual ICollection<Trainer> Trainers { get; set; } = new List<Trainer>();
    }
}
