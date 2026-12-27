using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FitLife360.Core.Ai;
using FitLife360.Core.Foods;
using FitLife360.Core.Interfaces;
using FitLife360.Core.Security;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Questions about foods in the Food encyclopedia. Code finds the foods, builds comparisons, lists and
    /// alternatives, and shows them itself. The model only explains the facts of one food.
    /// </summary>
    public sealed class FoodModule : IAiModule
    {
        public const string NothingPublished = "The Food encyclopedia has no published foods with checked values yet, so the Food Assistant has nothing to answer from.";

        public const string NotFound =
            "No published food with checked values matches this question.\n\n" +
            "Name a food from the Food encyclopedia, or ask which foods are high or low in a nutrient. For general questions, use the Assistant.";

        public const string Medical =
            "The Food Assistant cannot say whether a food suits, treats or prevents a health condition. Please ask your doctor or a registered dietitian, especially in pregnancy, with an allergy or when you take medicine.";

        private const int MaxListed = 8;

        private const string Energy = "ENERGY";
        private const string Protein = "PROTEIN";
        private const string Fiber = "FIBER_DIETARY";

        private readonly IFoodSearchService _foods;
        private readonly IFoodComparisonService _comparison;
        private readonly Func<Actor, Task<AiContext>> _records;

        /// <param name="records">Reads the person's own tracking records; called only when the person switched them on.</param>
        public FoodModule(IFoodSearchService foods, IFoodComparisonService comparison, Func<Actor, Task<AiContext>> records)
        {
            _foods = foods;
            _comparison = comparison;
            _records = records;
        }

        public string Key => AiTopics.Food;

        public string InstructionsFor(string languages) =>
            "You are the FitLife360 food assistant. You explain facts about foods to people in India.\n" +
            "Rules:\n" +
            "- Answer only in " + languages + ". Write food names in English letters.\n" +
            "- Use only the facts included with the question. Add nothing that you know from elsewhere.\n" +
            "- Copy amounts exactly as they are written, with their unit. Do not round, add, divide or estimate, and do not write \"twice\", \"half\" or percentages.\n" +
            "- If a value is not available, say that it is not available. It is not zero.\n" +
            "- Name a health effect only when the facts name it. If the facts do not answer the question, say so.\n" +
            "- Do not say that an amount is safe, enough or recommended, and do not say how much to eat.\n" +
            "- Do not name sources, studies or experts, and do not say that anything is verified. The page shows the sources.\n" +
            "- Do not call a food healthy or unhealthy, and do not compare it with other foods.\n" +
            "- Never name a disease the person may have and never give treatment advice. Mention a doctor only when the question is about health.\n" +
            "- Be short: 2 to 4 sentences, at most 80 words, in simple words. The page already shows all values, so name only those that matter for the question. No headings, tables, lists, bold or emoji.";

        public async Task<AiContext> GetContextAsync(AiQuestion question, Actor actor)
        {
            var foods = await _foods.GetPublicNutritionAsync();
            if (foods.Count == 0)
            {
                return Fixed(NothingPublished);
            }

            var asked = FoodQuestion.Read(question.Text, foods, question.EarlierFoods);
            if (asked.Foods.Count > 1)
            {
                return await CompareAsync(asked);
            }

            if (asked.Unclear.Count > 0 && !asked.IsMedical && (asked.Foods.Count == 0 || asked.WantsComparison))
            {
                return SeveralNames(asked);
            }

            if (asked.Foods.Count == 1)
            {
                return asked.WantsAlternatives && !asked.IsMedical ? Alternatives(asked, foods) : await ExplainAsync(asked, question, actor);
            }

            if (asked.IsMedical)
            {
                return Fixed(Medical);
            }

            // Without a known food, "alternatives to it" or "compare" is about a food that is not public.
            return asked.WantsList && !asked.WantsAlternatives ? Search(asked, foods) : Fixed(NotFound);
        }

        private async Task<AiContext> ExplainAsync(FoodQuestion asked, AiQuestion question, Actor actor)
        {
            var food = await _foods.GetPublicDetailsAsync(asked.Foods[0].Slug);
            if (food == null)
            {
                return Fixed(NotFound);
            }

            var answer = new FoodAnswer { Food = food, AskedCodes = Codes(asked), Slugs = new[] { food.Slug } };
            if (asked.IsMedical)
            {
                return new AiContext { Food = answer, Notice = Medical };
            }

            if (asked.WantsComparison)
            {
                return new AiContext { Food = answer, Notice = "Only " + food.Name + " was found. The other food is not published with checked values, so they cannot be compared." };
            }

            var missing = asked.Wishes.Where(w => !food.Nutrition.Nutrients.Any(n => n.Code == w.Code && n.Amount.HasValue)).ToList();
            if (missing.Count > 0 && missing.Count == asked.Wishes.Count)
            {
                return new AiContext { Food = answer, Notice = "The value for " + FoodFacts.Join(missing.Select(w => w.Label).ToList()) + " in " + food.Name + " is not available. That does not mean it is zero." };
            }

            var facts = FoodFacts.Describe(food);
            var records = question.UseMyRecords ? await _records(actor) : AiContext.None;
            var all = records.Text == null ? facts : facts + "\n\n" + records.Text;
            return new AiContext
            {
                Food = answer,
                Text = all,
                UsedLabel = records.UsedLabel,
                IsPersonal = records.IsPersonal,
                CheckAnswer = text => FoodFacts.CheckAnswer(text, all),
                WithoutHistory = true
            };
        }

        private async Task<AiContext> CompareAsync(FoodQuestion asked)
        {
            var result = await _comparison.CompareAsync(asked.Foods[0].Slug, asked.Foods[1].Slug);
            if (!result.Succeeded)
            {
                return Fixed(NotFound);
            }

            var answer = new FoodAnswer { Comparison = result.Value, AskedCodes = Codes(asked), Slugs = asked.Foods.Take(2).Select(f => f.Slug).ToList() };
            var summary = FoodFacts.Summarize(result.Value, answer.AskedCodes);
            return new AiContext
            {
                Food = answer,
                Notice = asked.IsMedical ? Medical
                    : asked.Foods.Count > 2 ? "Two foods can be compared at a time. This is " + asked.Foods[0].Name + " and " + asked.Foods[1].Name + ".\n\n" + summary
                    : summary
            };
        }

        /// <summary>
        /// Foods of the same category and state that are at least as good on every criterion and better on
        /// one. A food with a missing value is left out: missing is not zero.
        /// </summary>
        internal static AiContext Alternatives(FoodQuestion asked, IReadOnlyList<FoodNutrition> foods)
        {
            var food = asked.Foods[0];
            var isDefault = asked.Wishes.Count == 0;
            var wishes = isDefault
                ? new[] { Wish(Protein, true), Wish(Fiber, true), Wish(Energy, false) }
                : asked.Wishes;
            var known = wishes.Where(w => food.AmountOf(w.Code).HasValue).ToList();
            var unknown = wishes.Except(known).Select(w => w.Label).ToList();
            if (known.Count == 0 || !isDefault && unknown.Count > 0)
            {
                return Fixed("Alternatives to " + food.Name + " cannot be worked out, because its value for " + FoodFacts.Join(unknown) + " is not available.");
            }

            var candidates = foods.Where(f => f.Slug != food.Slug && f.CategorySlug == food.CategorySlug && f.PreparationState == food.PreparationState).ToList();
            var complete = candidates.Where(f => known.All(w => f.AmountOf(w.Code).HasValue)).ToList();
            var better = Sort(complete.Where(f => known.All(w => Difference(f, food, w) >= 0) && known.Any(w => Difference(f, food, w) > 0)), known[0]).Take(MaxListed).ToList();

            var criteria = (isDefault ? "There is no single measure of \"healthier\". " : string.Empty)
                + "These are foods of the same category (" + food.CategoryName + ") and state (" + FoodFacts.StateOf(food.PreparationState) + ") with "
                + (known.Count == 1
                    ? (known[0].WantsMore ? "more " : known[0].Code == Energy ? "fewer " : "less ") + known[0].Label + " per 100 g"
                    : FoodFacts.Join(known.Select(w => (w.WantsMore ? "at least as much " : "no more ") + w.Label).ToList()) + " per 100 g, and better on at least one of them")
                + ", sorted by " + known[0].Label + "."
                + (unknown.Count > 0 ? " Not used, because " + food.Name + " has no value for it: " + FoodFacts.Join(unknown) + "." : string.Empty)
                + LeftOut(candidates.Count - complete.Count);
            return new AiContext
            {
                Notice = better.Count == 0 ? "No other published food meets these criteria." : string.Empty,
                Food = new FoodAnswer
                {
                    Slugs = new[] { food.Slug },
                    List = new FoodList { Title = "Alternatives to " + food.Name, AlternativeTo = food, Criteria = criteria, Columns = Columns(known.Select(w => w.Code)), Foods = better }
                }
            };
        }

        internal static AiContext Search(FoodQuestion asked, IReadOnlyList<FoodNutrition> foods)
        {
            var codes = asked.Wishes.Select(w => w.Code).Concat(asked.Limits.Select(l => l.Code)).Distinct().ToList();
            var candidates = foods.Where(f => asked.CategorySlug == null || f.CategorySlug == asked.CategorySlug).ToList();
            var complete = candidates.Where(f => codes.All(c => f.AmountOf(c).HasValue)).ToList();
            var matches = complete.Where(f => asked.Limits.All(l => IsWithin(f, l))).ToList();
            var first = asked.Wishes.FirstOrDefault(w => w.IsExplicit) ?? asked.Wishes.FirstOrDefault();
            var sorted = first == null ? matches : Sort(matches, first).ToList();

            var criteria = "Published foods" + (asked.CategoryName == null ? string.Empty : " in the category " + asked.CategoryName)
                + (asked.Limits.Count == 0 ? string.Empty : " with " + FoodFacts.Join(asked.Limits.Select(l => (l.IsMaximum ? "at most " : "at least ") + l.Amount.ToString("0.###", CultureInfo.InvariantCulture) + " " + l.Unit + (l.Code == Energy ? string.Empty : " " + l.Label)).ToList()) + " per 100 g")
                + ", sorted by " + (first == null ? "name" : first.Label + ", " + (first.WantsMore ? "highest" : "lowest") + " first") + "."
                + (sorted.Count > MaxListed ? " The first " + MaxListed + " of " + sorted.Count + " are shown." : string.Empty)
                + LeftOut(candidates.Count - complete.Count);
            return new AiContext
            {
                Notice = sorted.Count == 0 ? "No published food meets these criteria." : string.Empty,
                Food = new FoodAnswer
                {
                    Slugs = sorted.Take(2).Select(f => f.Slug).ToList(),
                    List = new FoodList { Title = "Foods in the encyclopedia", Criteria = criteria, Columns = Columns(codes.Count == 0 ? new[] { Energy, Protein } : (IEnumerable<string>)codes), Foods = sorted.Take(MaxListed).ToList() }
                }
            };
        }

        private static AiContext SeveralNames(FoodQuestion asked)
        {
            var codes = Codes(asked);
            var foods = asked.Unclear;
            return new AiContext
            {
                Notice = string.Empty,
                Food = new FoodAnswer
                {
                    Slugs = foods.Take(2).Select(f => f.Slug).ToList(),
                    List = new FoodList { Title = "Foods with this or a similar name", Criteria = "Ask again with the full name, or open a food.", Columns = Columns(codes.Count == 0 ? new[] { Energy, Protein } : codes), Foods = foods.Take(MaxListed).ToList() }
                }
            };
        }

        private static AiContext Fixed(string notice) => new AiContext { Notice = notice };

        private static NutrientWish Wish(string code, bool more) => new NutrientWish { Code = code, Label = FoodQuestion.LabelOf(code), WantsMore = more };

        private static IReadOnlyCollection<string> Codes(FoodQuestion asked) => asked.Wishes.Select(w => w.Code).ToList();

        /// <summary>Above zero when the food is better than the other one. Both values must exist.</summary>
        private static decimal Difference(FoodNutrition food, FoodNutrition other, NutrientWish wish)
        {
            var difference = food.AmountOf(wish.Code).Value - other.AmountOf(wish.Code).Value;
            return wish.WantsMore ? difference : -difference;
        }

        private static IEnumerable<FoodNutrition> Sort(IEnumerable<FoodNutrition> foods, NutrientWish by)
        {
            return foods.OrderBy(f => by.WantsMore ? -f.AmountOf(by.Code).Value : f.AmountOf(by.Code).Value).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsWithin(FoodNutrition food, NutrientLimit limit)
        {
            var value = food.Amounts.First(a => a.Code == limit.Code);
            var amount = value.Amount.Value * Micrograms(value.Unit);
            var bound = limit.Amount * Micrograms(limit.Unit);
            return limit.IsMaximum ? amount <= bound : amount >= bound;
        }

        /// <summary>Energy has one unit only, so its factor does not matter.</summary>
        private static decimal Micrograms(string unit) => unit == "g" ? 1000000 : unit == "mg" ? 1000 : 1;

        private static string LeftOut(int count) =>
            count == 0 ? string.Empty : count == 1 ? " 1 food was left out because a value is not available." : " " + count + " foods were left out because a value is not available.";

        private static IReadOnlyList<FoodListColumn> Columns(IEnumerable<string> codes)
        {
            return codes.Select(c => new FoodListColumn { Code = c, Name = char.ToUpperInvariant(FoodQuestion.LabelOf(c)[0]) + FoodQuestion.LabelOf(c).Substring(1) }).ToList();
        }

    }
}
