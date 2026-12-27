using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>An entry in the exercise library.</summary>
    public class Exercise : BaseEntity
    {
        public string Name { get; set; }

        public string Slug { get; set; }

        public string Instructions { get; set; }

        public string SafetyNotes { get; set; }

        public MuscleGroup PrimaryMuscleGroup { get; set; }

        public ExerciseEquipment Equipment { get; set; }

        public DifficultyLevel Difficulty { get; set; }

        public string VideoUrl { get; set; }

        public bool IsPublished { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public byte[] RowVersion { get; set; }

        public virtual ICollection<WorkoutPlanExercise> PlanExercises { get; set; } = new List<WorkoutPlanExercise>();
    }
}
