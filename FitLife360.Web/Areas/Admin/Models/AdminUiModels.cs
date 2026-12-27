using System;
using FitLife360.Core.Enums;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class Breadcrumb
    {
        public Breadcrumb(string text, string url = null)
        {
            Text = text;
            Url = url;
        }

        public string Text { get; }

        /// <summary>Null for the current page (rendered as plain text).</summary>
        public string Url { get; }
    }

    public class PagerModel
    {
        public int Page { get; set; }

        public int TotalPages { get; set; }

        public int TotalCount { get; set; }

        public int FirstItem { get; set; }

        public int LastItem { get; set; }

        public string ItemName { get; set; }

        public Func<int, string> UrlForPage { get; set; }
    }

    /// <summary>A Bootstrap modal that confirms a POST action (e.g. deactivate, delete).</summary>
    public class ConfirmModalModel
    {
        public string Id { get; set; }

        public string Title { get; set; }

        public string Message { get; set; }

        public string ActionUrl { get; set; }

        public string ConfirmText { get; set; }

        public string ConfirmCssClass { get; set; } = "btn-danger";
    }

    public static class DisplayNames
    {
        public static string Of(SourceType type)
        {
            switch (type)
            {
                case SourceType.FoodCompositionTable: return "Food composition table";
                case SourceType.GovernmentDatabase: return "Government database";
                case SourceType.PeerReviewedJournal: return "Peer-reviewed journal";
                case SourceType.Book: return "Book";
                case SourceType.Website: return "Website";
                case SourceType.LaboratoryAnalysis: return "Laboratory analysis";
                default: return "Other";
            }
        }

        public static string Plural(int count, string singular, string plural)
        {
            return count + " " + (count == 1 ? singular : plural);
        }

        public static string Of(PreparationState state)
        {
            switch (state)
            {
                case PreparationState.Raw: return "Raw";
                case PreparationState.Cooked: return "Cooked";
                case PreparationState.Boiled: return "Boiled";
                case PreparationState.Roasted: return "Roasted";
                case PreparationState.Fried: return "Fried";
                case PreparationState.Dried: return "Dried";
                default: return "Other";
            }
        }

        public static string Of(VerificationStatus status)
        {
            switch (status)
            {
                case VerificationStatus.Verified: return "Verified";
                case VerificationStatus.Rejected: return "Rejected";
                default: return "Awaiting verification";
            }
        }
    }
}
