using System;
using System.Data.SqlClient;
using System.Web.Mvc;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Shows a plain message instead of a server error while the database does not have the Diet
    /// Planner's tables yet (migration AddDietPlanner).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class DietPlannerErrorAttribute : FilterAttribute, IExceptionFilter
    {
        private const int InvalidObjectName = 208;

        public void OnException(ExceptionContext filterContext)
        {
            if (filterContext.ExceptionHandled || !(filterContext.Exception.GetBaseException() is SqlException sql) || sql.Number != InvalidObjectName)
            {
                return;
            }

            filterContext.ExceptionHandled = true;
            filterContext.HttpContext.Response.StatusCode = 503;
            filterContext.HttpContext.Response.TrySkipIisCustomErrors = true;
            filterContext.Result = new ViewResult { ViewName = "~/Views/DietPlanner/NotReady.cshtml" };
        }
    }
}
