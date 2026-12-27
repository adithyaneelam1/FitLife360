using System.Web.Optimization;

namespace FitLife360.Web
{
    /// <summary>
    /// Bundling WITHOUT WebGrease minification.
    ///
    /// WebGrease (used by ScriptBundle/StyleBundle) predates ES2015 and modern CSS and throws
    /// on Bootstrap 5 / jQuery Validation 1.2x. Instead, plain bundles are used: in Release
    /// (debug="false") BundleTable's FileExtensionReplacementList automatically swaps each file
    /// for its vendor-supplied *.min.* version, which is then concatenated as-is.
    /// </summary>
    public static class BundleConfig
    {
        public static void RegisterBundles(BundleCollection bundles)
        {
            bundles.Add(Script("~/bundles/jquery",
                "~/Scripts/jquery-{version}.js"));

            bundles.Add(Script("~/bundles/jqueryval",
                "~/Scripts/jquery.validate.js",
                "~/Scripts/jquery.validate.unobtrusive.js"));

            bundles.Add(Script("~/bundles/bootstrap",
                "~/Scripts/bootstrap.bundle.js"));

            bundles.Add(Script("~/bundles/wellness",
                "~/Scripts/wellness-timer.js"));

            bundles.Add(Style("~/Content/bootstrap",
                "~/Content/bootstrap.css"));

            bundles.Add(Style("~/Content/site",
                "~/Content/site.css"));

            bundles.Add(Script("~/bundles/tracking",
                "~/Scripts/tracking.js"));

            bundles.Add(Script("~/bundles/assistant",
                "~/Scripts/assistant.js"));

            bundles.Add(Script("~/bundles/diet-planner",
                "~/Scripts/diet-planner.js"));

            // Admin area
            bundles.Add(Style("~/Content/admin",
                "~/Content/admin.css"));

            bundles.Add(Script("~/bundles/chart",
                "~/Scripts/chart.js"));

            bundles.Add(Script("~/bundles/admin",
                "~/Scripts/admin-dashboard.js"));
        }

        private static Bundle Script(string virtualPath, params string[] files)
        {
            return new Bundle(virtualPath, new ContentTypeTransform("text/javascript"))
            {
                // Prevents two files being concatenated into invalid JS (missing trailing ';').
                ConcatenationToken = ";" + System.Environment.NewLine
            }.Include(files);
        }

        private static Bundle Style(string virtualPath, params string[] files)
        {
            return new Bundle(virtualPath, new ContentTypeTransform("text/css")).Include(files);
        }

        /// <summary>
        /// No-op transform that only sets Content-Type. Required because the site sends
        /// "X-Content-Type-Options: nosniff", so browsers reject CSS/JS served as text/html.
        /// </summary>
        private sealed class ContentTypeTransform : IBundleTransform
        {
            private readonly string _contentType;

            public ContentTypeTransform(string contentType)
            {
                _contentType = contentType;
            }

            public void Process(BundleContext context, BundleResponse response)
            {
                response.ContentType = _contentType;
            }
        }
    }
}
