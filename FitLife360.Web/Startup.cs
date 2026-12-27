using Microsoft.Owin;
using Owin;

[assembly: OwinStartup(typeof(FitLife360.Web.Startup))]

namespace FitLife360.Web
{
    public partial class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            ConfigureAuth(app);
        }
    }
}
