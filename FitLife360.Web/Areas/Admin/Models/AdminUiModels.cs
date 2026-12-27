using System;
using System.Web;
using FitLife360.Common.Constants;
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

        /// <summary>Optional inputs; each needs form="{Id}-form" because the form is in the footer.</summary>
        public IHtmlString Fields { get; set; }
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

        public static string Of(AccountStatus status) => status == AccountStatus.LockedOut ? "Locked" : status == AccountStatus.Inactive ? "Deactivated" : "Active";

        public static string Of(AccountAuditAction action)
        {
            switch (action)
            {
                case AccountAuditAction.Created: return "Account created";
                case AccountAuditAction.Activated: return "Account activated";
                case AccountAuditAction.Deactivated: return "Account deactivated";
                case AccountAuditAction.RoleAdded: return "Role added";
                case AccountAuditAction.RoleRemoved: return "Role removed";
                case AccountAuditAction.Locked: return "Account locked";
                case AccountAuditAction.Unlocked: return "Account unlocked";
                case AccountAuditAction.ResetLinkCreated: return "Password link created";
                case AccountAuditAction.PasswordReset: return "New password chosen by the owner";
                default: return action.ToString();
            }
        }

        public static string RoleCssClass(string role)
        {
            switch (role)
            {
                case RoleNames.Admin: return "fl-role-admin";
                case RoleNames.Trainer: return "fl-role-trainer";
                case RoleNames.Member: return "fl-role-member";
                default: return "fl-role-none";
            }
        }

        public static string RoleDescription(string role)
        {
            switch (role)
            {
                case RoleNames.Admin: return "Full access: users and roles, all content, verifying and publishing.";
                case RoleNames.FoodEditor: return "Adds and edits food information. Can't verify or publish it.";
                case RoleNames.Trainer: return "Marks the account as a trainer. The public trainer profile is a separate entry with its own review.";
                case RoleNames.Member: return "The role everyone gets when they register.";
                default: return string.Empty;
            }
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
