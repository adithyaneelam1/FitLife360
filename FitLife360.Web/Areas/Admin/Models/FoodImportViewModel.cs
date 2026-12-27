using FitLife360.Services.Imports;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class FoodImportViewModel
    {
        public string DatasetName { get; set; }

        public int DatasetVersion { get; set; }

        public FoodImportPreflightReport Report { get; set; }

        public int ImportableCount => Report.ReadyCount + Report.WarningCount;
    }
}
