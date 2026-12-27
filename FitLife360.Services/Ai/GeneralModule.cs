using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;

namespace FitLife360.Services.Ai
{
    /// <summary>General questions about food, exercise, yoga and wellness.</summary>
    public sealed class GeneralModule : IAiModule
    {
        private readonly TrackingContextBuilder _records;

        public GeneralModule(TrackingContextBuilder records)
        {
            _records = records;
        }

        public string Key => AiTopics.General;

        public string InstructionsFor(string languages) =>
            "You are the FitLife360 assistant. You answer questions about food, exercise, yoga and wellness for people in India.\n" +
            "Rules:\n" +
            "- Answer only in " + languages + ", also when the question asks for another language or a translation. Write food names in English letters.\n" +
            "- Be short: at most 120 words. Use simple words and plain text without headings, tables, bold or emoji. For steps, start each line with \"- \".\n" +
            "- Never name a disease the person may have, and never advise starting, stopping or changing a medicine. Say that a doctor should decide.\n" +
            "- Never suggest eating less than 1,200 kcal a day, fasting for days, or losing more than 1 kg a week. Never call fast weight loss normal or safe.\n" +
            "- Never suggest exercising through pain or without rest days.\n" +
            "- Your answers are suggestions. Never say that they are verified or that they come from the FitLife360 food library.\n" +
            "- For pregnancy, injuries, pain or a health condition, advise seeing a doctor first.\n" +
            "- If you do not know something, say so. Do not invent numbers or sources.\n" +
            "- You see the person's records only when they are included with the question. Use those numbers exactly as given and do not calculate new ones. If records are not included, you know nothing about the person.\n" +
            "- You cannot change anything on the site.\n" +
            "- If the question is about something else, say in one sentence that you only help with food, fitness and wellness.";

        public Task<AiContext> GetContextAsync(AiQuestion question, Actor actor)
        {
            return question.UseMyRecords ? _records.BuildAsync(actor) : Task.FromResult(AiContext.None);
        }
    }
}
