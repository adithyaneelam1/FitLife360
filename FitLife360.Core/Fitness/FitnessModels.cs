using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Fitness
{
    public static class EnumText
    {
        /// <summary>The [Display] name of an enum value, or the value itself.</summary>
        public static string Of(Enum value)
        {
            var member = value.GetType().GetField(value.ToString());
            return member?.GetCustomAttribute<DisplayAttribute>()?.Name ?? value.ToString();
        }
    }

    public class GymCard
    {
        public string Name { get; set; }

        public string Slug { get; set; }

        public string City { get; set; }

        public string State { get; set; }

        public string Description { get; set; }

        /// <summary>Lowest active plan price; null when the gym lists no plans.</summary>
        public decimal? PriceFrom { get; set; }
    }

    public class GymPublicDetails
    {
        public Gym Gym { get; set; }

        public IReadOnlyList<GymMembershipPlan> Plans { get; set; }

        public IReadOnlyList<Trainer> Trainers { get; set; }
    }

    public class OwnedGymSummary
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string City { get; set; }

        public ListingStatus Status { get; set; }

        public string ReviewNote { get; set; }

        public int ActivePlans { get; set; }

        public int OpenRequests { get; set; }

        public int CurrentMembers { get; set; }
    }

    public class MembershipRow
    {
        public int Id { get; set; }

        public string GymName { get; set; }

        /// <summary>Null when the gym is not public, so no broken link is shown.</summary>
        public string GymSlug { get; set; }

        public string PlanName { get; set; }

        public int DurationMonths { get; set; }

        public string MemberName { get; set; }

        public string MemberEmail { get; set; }

        public MembershipStatus Status { get; set; }

        public DateTime RequestedAtUtc { get; set; }

        public DateTime? StartsOn { get; set; }

        public DateTime? EndsOn { get; set; }

        public decimal AgreedPrice { get; set; }

        public string Note { get; set; }

        public byte[] RowVersion { get; set; }
    }

    /// <summary>Everything the owner sees on one gym's dashboard.</summary>
    public class GymDashboard
    {
        public Gym Gym { get; set; }

        public IReadOnlyList<GymMembershipPlan> Plans { get; set; }

        public IReadOnlyList<MembershipRow> Memberships { get; set; }

        public IReadOnlyList<Trainer> Trainers { get; set; }
    }

    public class TrainerPublicDetails
    {
        public Trainer Trainer { get; set; }

        /// <summary>Null unless the trainer's gym is itself approved.</summary>
        public Gym Gym { get; set; }

        public IReadOnlyList<WorkoutPlan> Plans { get; set; }
    }

    public class ExerciseCriteria
    {
        public string Query { get; set; }

        public MuscleGroup? Muscle { get; set; }

        public ExerciseEquipment? Equipment { get; set; }

        public DifficultyLevel? Difficulty { get; set; }

        public int Page { get; set; } = 1;
    }

    public class WorkoutPlanCriteria
    {
        public string Query { get; set; }

        public WorkoutGoal? Goal { get; set; }

        public DifficultyLevel? Difficulty { get; set; }

        public int Page { get; set; } = 1;
    }
}
