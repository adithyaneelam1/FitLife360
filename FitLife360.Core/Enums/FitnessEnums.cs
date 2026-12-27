using System.ComponentModel.DataAnnotations;

namespace FitLife360.Core.Enums
{
    /// <summary>Admin review state of a gym or trainer listing. Only Approved listings are public.</summary>
    public enum ListingStatus
    {
        [Display(Name = "Waiting for review")]
        Pending = 0,
        Approved = 1,
        Rejected = 2,
        Suspended = 3
    }

    /// <summary>Expiry is derived from EndsOn, so it is not a stored status.</summary>
    public enum MembershipStatus
    {
        Requested = 0,
        Active = 1,
        Rejected = 2,
        Cancelled = 3
    }

    public enum DifficultyLevel
    {
        Beginner = 0,
        Intermediate = 1,
        Advanced = 2
    }

    public enum MuscleGroup
    {
        [Display(Name = "Full body")]
        FullBody = 0,
        Chest = 1,
        Back = 2,
        Shoulders = 3,
        Arms = 4,
        Core = 5,
        Legs = 6,
        Glutes = 7,
        Cardio = 8,
        Mobility = 9
    }

    public enum ExerciseEquipment
    {
        [Display(Name = "No equipment")]
        None = 0,
        Dumbbells = 1,
        Barbell = 2,
        Kettlebell = 3,
        [Display(Name = "Resistance band")]
        ResistanceBand = 4,
        Machine = 5,
        Cable = 6,
        Bench = 7,
        [Display(Name = "Pull-up bar")]
        PullUpBar = 8,
        Other = 99
    }

    public enum WorkoutGoal
    {
        [Display(Name = "General fitness")]
        GeneralFitness = 0,
        Strength = 1,
        [Display(Name = "Muscle gain")]
        MuscleGain = 2,
        [Display(Name = "Fat loss")]
        FatLoss = 3,
        Endurance = 4,
        Mobility = 5
    }
}
