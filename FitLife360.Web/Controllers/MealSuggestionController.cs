using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using System.Web.SessionState;
using FitLife360.Core.Ai;
using FitLife360.Core.Enums;
using FitLife360.Services.Diet;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;

namespace FitLife360.Web.Controllers
{
    /// <summary>
    /// An AI suggestion for one meal of a plan. It is only shown; the person decides whether to use it.
    /// Without session state, so a slow answer does not hold up the person's other pages.
    /// </summary>
    [MissingTableError("~/Views/DietPlanner/NotReady.cshtml")]
    [SessionState(SessionStateBehavior.Disabled)]
    public class MealSuggestionController : TrackingControllerBase
    {
        // POST: /mealsuggestion/ask/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Ask(int id, int day, MealType meal)
        {
            var plans = new MealPlanService(Db);
            var view = await plans.GetAsync(id, CurrentActor);
            if (view == null || day < 0 || day >= view.Plan.Days || !DietRules.Meals.Contains(meal))
            {
                return Message(404, "This plan was not found.");
            }

            if (AiConfig.Settings.Enabled)
            {
                // Longer than the queue and the answer together, so ASP.NET does not end the request first.
                Server.ScriptTimeout = (int)(AiConfig.Settings.FirstTextTimeout + AiConfig.Settings.TotalTimeout).TotalSeconds + 30;
            }

            var candidates = await plans.GetMealCandidatesAsync(view, day, meal);
            var suggestion = await AiConfig.CreateMealSuggestions().SuggestAsync(candidates, meal, CurrentActor, Response.ClientDisconnectedToken);
            if (suggestion.Error != AiErrorKind.None)
            {
                return Message(503, suggestion.ErrorMessage);
            }

            return PartialView("~/Views/DietPlanner/_MealOption.cshtml", new MealOptionViewModel { Plan = view.Plan, Day = day, Meal = meal, IsAi = true, Foods = MealPlanService.FillMeal(view.Plan, day, meal, suggestion.Foods) });
        }

        private ActionResult Message(int status, string text)
        {
            Response.StatusCode = status;
            Response.TrySkipIisCustomErrors = true;
            return Content(text, "text/plain");
        }
    }
}
