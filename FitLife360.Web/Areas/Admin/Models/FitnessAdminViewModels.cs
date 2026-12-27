using System;
using System.Collections.Generic;
using FitLife360.Core.Common;
using FitLife360.Core.Entities.Fitness;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class ListingRow
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string City { get; set; }

        public DateTime SubmittedAtUtc { get; set; }
    }

    /// <summary>The review queue for gyms or trainers.</summary>
    public class ListingQueueViewModel
    {
        public string Plural { get; set; }

        public ListingStatus Status { get; set; }

        public PagedResult<ListingRow> Results { get; set; }
    }

    public class ListingReviewViewModel
    {
        public string Plural { get; set; }

        public int Id { get; set; }

        public string Name { get; set; }

        public ListingStatus Status { get; set; }

        public string UserId { get; set; }

        /// <summary>Name and email of the person who submitted the listing.</summary>
        public string SubmittedBy { get; set; }

        public DateTime SubmittedAtUtc { get; set; }

        public string ReviewNote { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        public string RowVersion { get; set; }

        public IReadOnlyList<KeyValuePair<string, string>> Fields { get; set; }
    }

    public class ExerciseAdminViewModel
    {
        public ExerciseCriteria Criteria { get; set; }

        public PagedResult<Exercise> Results { get; set; }
    }

    public class ExerciseFormViewModel
    {
        /// <summary>Null when a new exercise is added.</summary>
        public Exercise Exercise { get; set; }

        public ExerciseInput Input { get; set; }
    }
}
