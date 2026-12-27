using FitLife360.Core.Accounts;
using FitLife360.Core.Common;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class UsersIndexViewModel
    {
        public UserListCriteria Criteria { get; set; }

        public PagedResult<UserListItem> Results { get; set; }
    }

    public class UserHistoryViewModel
    {
        public AccountAuditCriteria Criteria { get; set; }

        public PagedResult<AccountAuditItem> Results { get; set; }
    }

    public class ResetLinkViewModel
    {
        public string UserId { get; set; }

        public string FullName { get; set; }

        public string Email { get; set; }

        public string Url { get; set; }

        public bool IsLocked { get; set; }
    }
}
