using System.Collections.Generic;
using System.Web.Mvc;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;

namespace FitLife360.Web.Models
{
    /// <summary>A public directory page: results plus the search text and city filter.</summary>
    public class DirectoryViewModel<T>
    {
        public string Query { get; set; }

        public string City { get; set; }

        public IReadOnlyList<string> Cities { get; set; }

        public PagedResult<T> Results { get; set; }
    }

    public class ExerciseLibraryViewModel
    {
        public ExerciseCriteria Criteria { get; set; }

        public PagedResult<Exercise> Results { get; set; }
    }

    public class WorkoutLibraryViewModel
    {
        public WorkoutPlanCriteria Criteria { get; set; }

        public PagedResult<WorkoutPlan> Results { get; set; }
    }

    public class MembershipPlanFormViewModel
    {
        public int GymId { get; set; }

        public string GymName { get; set; }

        public MembershipPlanInput Input { get; set; }
    }

    public class TrainerProfileViewModel
    {
        /// <summary>Null until the profile is first saved.</summary>
        public ListingStatus? Status { get; set; }

        public string ReviewNote { get; set; }

        public string Slug { get; set; }

        public TrainerInput Input { get; set; }

        public IEnumerable<SelectListItem> Gyms { get; set; }
    }

    public class WorkoutPlanEditorViewModel
    {
        public WorkoutPlan Plan { get; set; }

        public string RowVersion { get; set; }

        public WorkoutPlanInput Input { get; set; }

        public PlanExerciseInput NewExercise { get; set; }

        public IEnumerable<SelectListItem> ExerciseOptions { get; set; }
    }

    public class ManagedPlansViewModel
    {
        public bool CanCreate { get; set; }

        public PagedResult<WorkoutPlan> Plans { get; set; }
    }
}
