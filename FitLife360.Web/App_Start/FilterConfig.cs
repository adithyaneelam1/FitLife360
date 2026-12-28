using System.Web.Mvc;

namespace FitLife360.Web
{
    public static class FilterConfig
    {
        public static void RegisterGlobalFilters(GlobalFilterCollection filters)
        {
            filters.Add(new Infrastructure.LogErrorsAttribute());

            // Rejected anti-forgery tokens -> friendly 400 page (validation itself is unchanged).
            filters.Add(new Infrastructure.AntiForgeryErrorAttribute());
        }
    }
}
