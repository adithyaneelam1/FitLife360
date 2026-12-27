using System.Web.Mvc;
using System.Web.UI;
using FitLife360.Web.Infrastructure;

namespace FitLife360.Web.Areas.Admin.Controllers
{
    /// <summary>Base of all Admin-area controllers; Admin pages are never cached.</summary>
    [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
    public abstract class AdminControllerBase : AppControllerBase
    {
    }
}
