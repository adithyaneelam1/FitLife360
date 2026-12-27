using System.Collections.Generic;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>A structured plan of exercises, written by a trainer or by FitLife360 (no trainer).</summary>
    public class WorkoutPlan : BaseEntity
    {
        public int? TrainerId { get; set; }

        public virtual Trainer Trainer { get; set; }

        public string Name { get; set; }

        public string Slug { get; set; }

        public string Description { get; set; }

        public WorkoutGoal Goal { get; set; }

        public DifficultyLevel Difficulty { get; set; }

        public int DurationWeeks { get; set; }

        public int DaysPerWeek { get; set; }

        public bool IsPublished { get; set; }

        public string CreatedByUserId { get; set; }

        public string UpdatedByUserId { get; set; }

        public byte[] RowVersion { get; set; }

        public virtual ICollection<WorkoutPlanExercise> Exercises { get; set; } = new List<WorkoutPlanExercise>();
    }
}
