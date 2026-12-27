using FitLife360.Core.Common;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Diet;

namespace FitLife360.Web.Areas.Admin.Models
{
    public class FoodDietIndexViewModel
    {
        public string Query { get; set; }

        public bool OnlyNotConfirmed { get; set; }

        public PagedResult<FoodDietRow> Results { get; set; }
    }

    public class FoodDietEditViewModel
    {
        public int FoodId { get; set; }

        public string FoodName { get; set; }

        /// <summary>Null when nothing is confirmed yet.</summary>
        public FoodDietInfo Info { get; set; }

        public FoodDietInput Input { get; set; }
    }
}
