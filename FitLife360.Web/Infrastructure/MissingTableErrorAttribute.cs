using System;
using System.Data.SqlClient;
using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Shows a plain "not ready" page instead of a server error while the database does not have a
    /// module's tables yet, because its migration has not been run.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class MissingTableErrorAttribute : FilterAttribute, IExceptionFilter
    {
        private const int InvalidObjectName = 208;

        private readonly string _viewName;

        public MissingTableErrorAttribute(string viewName)
        {
            _viewName = viewName;
        }

        public void OnException(ExceptionContext filterContext)
        {
            if (filterContext.ExceptionHandled || !(filterContext.Exception.GetBaseException() is SqlException sql) || sql.Number != InvalidObjectName)
            {
                return;
            }

            filterContext.ExceptionHandled = true;
            filterContext.HttpContext.Response.StatusCode = 503;
            filterContext.HttpContext.Response.TrySkipIisCustomErrors = true;
            filterContext.Result = new ViewResult { ViewName = _viewName };
        }
    }
}
