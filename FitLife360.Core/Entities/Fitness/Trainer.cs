using System;
using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>A personal trainer's public profile; public only when Approved.</summary>
    public class Trainer : BaseEntity
    {
        /// <summary>AspNetUsers.Id (no FK); one profile per user.</summary>
        public string UserId { get; set; }

        /// <summary>Optional gym where the trainer works.</summary>
        public int? GymId { get; set; }

        public virtual Gym Gym { get; set; }

        public string DisplayName { get; set; }

        public string Slug { get; set; }

        public string Bio { get; set; }

        public string Specialties { get; set; }

        public string Certifications { get; set; }

        public int? YearsOfExperience { get; set; }

        public string City { get; set; }

        public ListingStatus Status { get; set; } = ListingStatus.Pending;

        public string ReviewNote { get; set; }

        public string ReviewedByUserId { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        public byte[] RowVersion { get; set; }

        public virtual ICollection<WorkoutPlan> WorkoutPlans { get; set; } = new List<WorkoutPlan>();
    }
}
