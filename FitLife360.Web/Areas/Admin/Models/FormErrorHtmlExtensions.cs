using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Web.Mvc.Html;

namespace FitLife360.Web.Areas.Admin.Models
{
    public static class FormErrorHtmlExtensions
    {
        /// <summary>
        /// Summary of form-level errors only (field errors are shown beside their fields). Renders nothing
        /// when there are none, so an empty "Please fix the problems below" box never appears.
        /// </summary>
        public static IHtmlString FormErrors(this HtmlHelper html)
        {
            var state = html.ViewData.ModelState;
            var hasFormErrors = state.ContainsKey(string.Empty) && state[string.Empty].Errors.Any();
            return hasFormErrors
                ? html.ValidationSummary(true, "Please fix the problems below:", new { @class = "alert alert-danger", role = "alert" })
                : MvcHtmlString.Empty;
        }
    }
}
