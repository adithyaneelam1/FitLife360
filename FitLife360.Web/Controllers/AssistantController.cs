using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.SessionState;
using System.Web.UI;
using FitLife360.Core.Ai;
using FitLife360.Web.Infrastructure;
using FitLife360.Web.Models;
using Newtonsoft.Json;

namespace FitLife360.Web.Controllers
{
    /// <summary>The AI assistant. Without session state, so a slow answer does not hold up the person's other pages.</summary>
    [FitLifeAuthorize]
    [SessionState(SessionStateBehavior.Disabled)]
    public class AssistantController : AppControllerBase
    {
        // GET: /assistant
        [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
        public ActionResult Index() => Page(AiTopics.General, "Assistant");

        // GET: /assistant/food
        [OutputCache(NoStore = true, Duration = 0, Location = OutputCacheLocation.None)]
        public ActionResult Food() => Page(AiTopics.Food, "Food Assistant");

        private ActionResult Page(string topic, string title)
        {
            ViewBag.Title = title;
            if (!AiConfig.Settings.Enabled)
            {
                Response.StatusCode = 503;
                Response.TrySkipIisCustomErrors = true;
                return View("Index", new AssistantViewModel { Topic = topic });
            }

            var conversation = AiConfig.Conversations.Find(CurrentActor.UserId, topic);
            return View("Index", conversation == null
                ? new AssistantViewModel { Enabled = true, Topic = topic }
                : new AssistantViewModel { Enabled = true, Topic = topic, ConversationId = conversation.Id, UseMyRecords = conversation.UseMyRecords, Messages = conversation.Messages });
        }

        /// <summary>
        /// The answer as lines of JSON, sent while the model is writing. Errors before the first text
        /// have their own status code. Any text is allowed ("BMI &lt;b"): it is only ever shown as text.
        /// </summary>
        // POST: /assistant/send
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ValidateInput(false)]
        public async Task<ActionResult> Send(string conversationId, string question, bool useMyRecords = false, string topic = null)
        {
            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            var started = false;
            using (var gone = CancellationTokenSource.CreateLinkedTokenSource(Response.ClientDisconnectedToken))
            {
                if (AiConfig.Settings.Enabled)
                {
                    // Longer than the queue and the answer together, so ASP.NET does not end the request first.
                    Server.ScriptTimeout = (int)(AiConfig.Settings.FirstTextTimeout + AiConfig.Settings.TotalTimeout).TotalSeconds + 30;
                }

                async Task SendLineAsync(object line)
                {
                    if (!started)
                    {
                        started = true;
                        Response.ContentType = "application/x-ndjson"; // not compressed by IIS, which would hold it back
                    }

                    try
                    {
                        Response.Write(JsonConvert.SerializeObject(line) + "\n");
                        await Response.FlushAsync();
                    }
                    catch (HttpException)
                    {
                        gone.Cancel(); // the page was closed
                    }
                }

                var result = await AiConfig.CreateChat(Db, topic).AskAsync(
                    new AiQuestion { ConversationId = conversationId, Text = question, UseMyRecords = useMyRecords },
                    CurrentActor, text => SendLineAsync(new { type = "text", text }), gone.Token, food => SendLineAsync(new { type = "food", html = Render("_FoodAnswer", food) }));

                if (result.Error == AiErrorKind.Cancelled)
                {
                    return new EmptyResult();
                }

                if (result.Error == AiErrorKind.None)
                {
                    await SendLineAsync(new { type = "done", conversationId = result.ConversationId, restarted = result.Restarted, used = result.UsedLabel, cutOff = result.WasCutOff, notice = result.Notice });
                    return new EmptyResult();
                }

                if (!started)
                {
                    Response.StatusCode = StatusFor(result.Error);
                    Response.TrySkipIisCustomErrors = true;
                }

                await SendLineAsync(new { type = "error", message = result.ErrorMessage });
                return new EmptyResult();
            }
        }

        // POST: /assistant/clear
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Clear(string topic = null)
        {
            var isFood = topic == AiTopics.Food;
            AiConfig.Conversations.Clear(CurrentActor.UserId, isFood ? AiTopics.Food : AiTopics.General);
            return RedirectToAction(isFood ? "Food" : "Index");
        }

        /// <summary>The same view as on the page itself, so its text is encoded in one place.</summary>
        private string Render(string view, object model)
        {
            using (var writer = new StringWriter())
            {
                var found = ViewEngines.Engines.FindPartialView(ControllerContext, view);
                found.View.Render(new ViewContext(ControllerContext, found.View, new ViewDataDictionary(model), TempData, writer), writer);
                return writer.ToString();
            }
        }

        private static int StatusFor(AiErrorKind error)
        {
            switch (error)
            {
                case AiErrorKind.InvalidInput:
                    return 400;
                case AiErrorKind.Busy:
                case AiErrorKind.LimitReached:
                    return 429;
                case AiErrorKind.BadResponse:
                    return 502;
                case AiErrorKind.Timeout:
                    return 504;
                default:
                    return 503;
            }
        }
    }
}
