namespace FitLife360.Core.Entities.Fitness
{
    /// <summary>One exercise on one day of a plan's weekly cycle.</summary>
    public class WorkoutPlanExercise : BaseEntity
    {
        public int WorkoutPlanId { get; set; }

        public virtual WorkoutPlan WorkoutPlan { get; set; }

        public int ExerciseId { get; set; }

        public virtual Exercise Exercise { get; set; }

        /// <summary>1 to DaysPerWeek.</summary>
        public int DayNumber { get; set; }

        public int SortOrder { get; set; }

        public int Sets { get; set; }

        /// <summary>Text, because ranges are common ("8-12"); null for timed exercises.</summary>
        public string Reps { get; set; }

        public int? DurationSeconds { get; set; }

        public int? RestSeconds { get; set; }

        public string Notes { get; set; }
    }
}
