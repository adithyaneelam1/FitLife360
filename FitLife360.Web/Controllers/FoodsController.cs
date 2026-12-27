using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using FitLife360.Core.Foods;
using FitLife360.Data;
using FitLife360.Services.Foods;
using FitLife360.Web.Models;
using Microsoft.AspNet.Identity.Owin;

namespace FitLife360.Web.Controllers
{
    public class FoodsController : Controller
    {
        private FoodSearchService SearchService =>
            new FoodSearchService(HttpContext.GetOwinContext().Get<FitLife360DbContext>());

        private FoodComparisonService ComparisonService =>
            new FoodComparisonService(HttpContext.GetOwinContext().Get<FitLife360DbContext>());

        // GET: /foods
        public async Task<ActionResult> Index(FoodSearchCriteria criteria)
        {
            var results = await SearchService.SearchAsync(criteria ?? new FoodSearchCriteria());
            ViewBag.Title = "Food library";
            return View(new FoodLibraryViewModel
            {
                Results = results,
                Categories = await SearchService.GetPublicCategoriesAsync("en")
            });
        }

        // GET: /foods/details/banana
        public async Task<ActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return HttpNotFound();
            }

            var food = await SearchService.GetPublicDetailsAsync(id);
            if (food == null)
            {
                return HttpNotFound();
            }

            ViewBag.Title = food.Name;
            return View(food);
        }

        // GET: /foods/categories?language=te
        public async Task<ActionResult> Categories(string language = "en")
        {
            language = NormalizeLanguage(language);
            var categories = await SearchService.GetPublicCategoriesAsync(language);
            ViewBag.Title = "Food categories";
            return View(new FoodCategoriesViewModel { LanguageCode = language, Categories = categories });
        }

        // GET: /foods/category/fruits?language=te&page=2
        public async Task<ActionResult> Category(string id, FoodSearchCriteria criteria, string language = "en")
        {
            language = NormalizeLanguage(language);
            var category = await SearchService.GetPublicCategoryAsync(id, language);
            if (category == null)
            {
                return HttpNotFound();
            }

            criteria = criteria ?? new FoodSearchCriteria();
            criteria.CategorySlug = category.Slug;
            criteria.PageSize = FoodSearchRules.DefaultPageSize;
            var foods = await SearchService.SearchAsync(criteria);
            ViewBag.Title = category.Name;
            return View(new FoodCategoryViewModel { LanguageCode = language, Category = category, Foods = foods });
        }

        // GET: /foods/compare?first=apple&second=banana
        public async Task<ActionResult> Compare(string first, string second)
        {
            var model = new FoodComparisonViewModel
            {
                FirstSlug = first,
                SecondSlug = second,
                Options = await SearchService.GetComparisonOptionsAsync()
            };

            if (!string.IsNullOrWhiteSpace(first) && !string.IsNullOrWhiteSpace(second))
            {
                var result = await ComparisonService.CompareAsync(first, second);
                if (result.Succeeded)
                {
                    model.Comparison = result.Value;
                }
                else
                {
                    model.Error = string.Join(" ", result.Errors);
                }
            }
            else if (!string.IsNullOrWhiteSpace(first) || !string.IsNullOrWhiteSpace(second))
            {
                model.Error = "Choose another food to complete the comparison.";
            }

            ViewBag.Title = "Compare foods";
            return View(model);
        }

        private static string NormalizeLanguage(string language)
        {
            language = (language ?? string.Empty).Trim().ToLowerInvariant();
            return language == "te" || language == "hi" ? language : "en";
        }
    }
}
