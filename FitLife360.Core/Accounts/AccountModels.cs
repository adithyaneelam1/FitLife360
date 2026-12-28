using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using FitLife360.Core.Enums;

namespace FitLife360.Core.Accounts
{
    public class UserListCriteria
    {
        /// <summary>Matches in the "role" filter for accounts without any role.</summary>
        public const string NoRole = "None";

        public string Query { get; set; }

        /// <summary>A role name, <see cref="NoRole"/>, or null for everyone.</summary>
        public string Role { get; set; }

        public AccountStatus? Status { get; set; }

        public int Page { get; set; } = 1;
    }

    /// <summary>Account facts only. Admins never see a member's private tracking or diet records.</summary>
    public class UserListItem
    {
        public string Id { get; set; }

        public string FullName { get; set; }

        public string Email { get; set; }

        public DateTime RegisteredAtUtc { get; set; }

        public AccountStatus Status { get; set; }

        public IReadOnlyList<string> Roles { get; set; } = new List<string>();
    }

    public class UserDetails : UserListItem
    {
        public bool HasPassword { get; set; }

        /// <summary>Wrong passwords when an Admin confirms an action. Failed sign-ins are limited without touching the account.</summary>
        public int FailedPasswordChecks { get; set; }

        /// <summary>Set only while the account is locked.</summary>
        public DateTime? LockedUntilUtc { get; set; }

        public bool IsLockedIndefinitely { get; set; }

        /// <summary>The Admin is looking at their own account.</summary>
        public bool IsSelf { get; set; }

        /// <summary>No other Admin could sign in if this one lost access.</summary>
        public bool IsLastActiveAdmin { get; set; }

        public IReadOnlyList<AccountAuditItem> RecentHistory { get; set; } = new List<AccountAuditItem>();
    }

    public class CreateUserInput
    {
        [Required(ErrorMessage = "Enter the first name.")]
        [StringLength(50, ErrorMessage = "The first name can have at most 50 characters.")]
        [Display(Name = "First name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Enter the last name.")]
        [StringLength(50, ErrorMessage = "The last name can have at most 50 characters.")]
        [Display(Name = "Last name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Enter the email address.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(256, ErrorMessage = "The email address can have at most 256 characters.")]
        [Display(Name = "Email")]
        public string Email { get; set; }
    }

    /// <summary>A one-time code. It is shown once to the Admin and never stored or logged.</summary>
    public class PasswordResetCode
    {
        public string UserId { get; set; }

        public string FullName { get; set; }

        public string Email { get; set; }

        public string Code { get; set; }

        public bool IsLocked { get; set; }
    }

    public class AccountAuditCriteria
    {
        public string Query { get; set; }

        public string UserId { get; set; }

        public AccountAuditAction? Action { get; set; }

        public int Page { get; set; } = 1;
    }

    public class AccountAuditItem
    {
        public AccountAuditAction Action { get; set; }

        public string TargetUserId { get; set; }

        public string TargetDisplayName { get; set; }

        public string ActorDisplayName { get; set; }

        public DateTime OccurredAtUtc { get; set; }

        public string Details { get; set; }
    }
}
