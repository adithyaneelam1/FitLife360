using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Web.Mvc;
using System.Web.Mvc.Html;
using FitLife360.Core.Common;
using FitLife360.Core.Enums;
using FitLife360.Core.Fitness;
using FitLife360.Services.Wellness;
using FitLife360.Web.Areas.Admin.Models;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>Form fields, badges and the pager shared by the fitness pages.</summary>
    public static class FitnessHtmlExtensions
    {
        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        public static string Money(decimal value) => "₹" + value.ToString(value % 1 == 0 ? "N0" : "N2", India);

        public static string Date(DateTime? value) => value.HasValue ? value.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) : "—";

        /// <summary>A stored UTC time as India time, for example "Sun 10 Jan 2027, 6:30 AM".</summary>
        public static string IndiaDateTime(DateTime utc) => YogaRules.ToIndia(utc).ToString("ddd dd MMM yyyy, h:mm tt", CultureInfo.InvariantCulture);

        /// <summary>A measured amount, for example "1,250 kcal"; a missing one is never shown as zero.</summary>
        public static string Amount(decimal? value, string unit) => value.HasValue ? value.Value.ToString("#,0.#", CultureInfo.InvariantCulture) + " " + unit : "Not available";

        public static string PriceOrFree(decimal price) => price == 0 ? "Free" : Money(price);

        public static string Months(int months) => months == 1 ? "1 month" : months + " months";

        /// <summary>First part of a long text, for cards.</summary>
        public static string Excerpt(string text, int length = 140)
        {
            return text == null || text.Length <= length ? text : text.Substring(0, length).TrimEnd() + "…";
        }

        public static IEnumerable<SelectListItem> Options<TEnum>() where TEnum : struct
        {
            return Enum.GetValues(typeof(TEnum)).Cast<Enum>().Select(v => new SelectListItem { Value = v.ToString(), Text = EnumText.Of(v) });
        }

        /// <summary>Label, input (a text area when rows is set) and validation message in a grid column.</summary>
        /// <param name="showOptional">False when the field is required only in some cases, so "(optional)" would mislead.</param>
        public static MvcHtmlString FieldFor<TModel, TValue>(this HtmlHelper<TModel> html, Expression<Func<TModel, TValue>> field, string column, string type = "text", string hint = null, int rows = 0, bool showOptional = true)
        {
            var attributes = Attributes(html, field, hint, "form-control");
            if (rows > 0)
            {
                return Wrap(html, field, column, hint, html.TextAreaFor(field, rows, 40, attributes), showOptional);
            }

            attributes["type"] = type;
            if (type == "number")
            {
                attributes["step"] = typeof(TValue) == typeof(decimal?) ? "0.01" : "1";
            }

            return Wrap(html, field, column, hint, html.TextBoxFor(field, type == "number" ? "{0:0.##}" : type == "date" ? "{0:yyyy-MM-dd}" : type == "datetime-local" ? "{0:yyyy-MM-ddTHH:mm}" : null, attributes), showOptional);
        }

        public static MvcHtmlString SelectFieldFor<TModel, TValue>(this HtmlHelper<TModel> html, Expression<Func<TModel, TValue>> field, IEnumerable<SelectListItem> options, string column, string placeholder = "Choose…", string hint = null)
        {
            return Wrap(html, field, column, hint, html.DropDownListFor(field, options, placeholder, Attributes(html, field, hint, "form-select")));
        }

        public static MvcHtmlString StatusBadge(this HtmlHelper html, ListingStatus status)
        {
            var css = status == ListingStatus.Approved ? "text-bg-success" : status == ListingStatus.Pending ? "text-bg-warning" : "text-bg-danger";
            return Badge(css, EnumText.Of(status));
        }

        public static MvcHtmlString Badge(string css, string text)
        {
            var badge = new TagBuilder("span");
            badge.AddCssClass("badge " + css);
            badge.SetInnerText(text);
            return MvcHtmlString.Create(badge.ToString());
        }

        public static MvcHtmlString Pager<T>(this HtmlHelper html, PagedResult<T> results, string singular, string plural, Func<int, string> urlForPage)
        {
            if (results.TotalCount == 0)
            {
                return MvcHtmlString.Empty; // the page shows its own empty message
            }

            return html.Partial("~/Areas/Admin/Views/Shared/_Pager.cshtml", new PagerModel
            {
                Page = results.Page,
                TotalPages = results.TotalPages,
                TotalCount = results.TotalCount,
                FirstItem = results.FirstItem,
                LastItem = results.LastItem,
                ItemName = results.TotalCount == 1 ? singular : plural,
                UrlForPage = urlForPage
            });
        }

        private static IDictionary<string, object> Attributes<TModel, TValue>(HtmlHelper<TModel> html, Expression<Func<TModel, TValue>> field, string hint, string css)
        {
            var attributes = new Dictionary<string, object> { { "class", css } };
            if (hint != null)
            {
                attributes["aria-describedby"] = html.IdFor(field) + "-hint";
            }

            return attributes;
        }

        private static MvcHtmlString Wrap<TModel, TValue>(HtmlHelper<TModel> html, Expression<Func<TModel, TValue>> field, string column, string hint, MvcHtmlString input, bool showOptional = true)
        {
            var div = new TagBuilder("div");
            div.AddCssClass(column);
            var optional = !showOptional || ModelMetadata.FromLambdaExpression(field, html.ViewData).IsRequired ? null : " <span class=\"text-secondary small\">(optional)</span>";
            var hintHtml = hint == null ? null : "<div class=\"form-text\" id=\"" + html.IdFor(field) + "-hint\">" + html.Encode(hint) + "</div>";
            div.InnerHtml = html.LabelFor(field, new { @class = "form-label fw-semibold" }) + optional + input + hintHtml +
                            html.ValidationMessageFor(field, "", new { @class = "text-danger small" });
            return MvcHtmlString.Create(div.ToString());
        }
    }
}
