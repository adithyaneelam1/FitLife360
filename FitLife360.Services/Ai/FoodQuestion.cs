using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using FitLife360.Core.Foods;
using FitLife360.Services.Common;

namespace FitLife360.Services.Ai
{
    /// <summary>"High in protein" or "low in calories".</summary>
    public sealed class NutrientWish
    {
        public string Code { get; set; }

        /// <summary>As written in a sentence: "protein", "calories".</summary>
        public string Label { get; set; }

        public bool WantsMore { get; set; }

        /// <summary>False when the question names the nutrient without "high", "low" or a similar word.</summary>
        public bool IsExplicit { get; set; }
    }

    /// <summary>"Under 100 calories".</summary>
    public sealed class NutrientLimit
    {
        public string Code { get; set; }

        public string Label { get; set; }

        public decimal Amount { get; set; }

        /// <summary>kcal, g, mg or µg.</summary>
        public string Unit { get; set; }

        public bool IsMaximum { get; set; }
    }

    /// <summary>
    /// What a question asks for, read by code. The model never chooses foods: only names of public
    /// foods are recognised, so a draft, archived or unverified food cannot be found by its name.
    /// </summary>
    public sealed class FoodQuestion
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private static readonly (string Code, string Label, bool WantsMore, Regex Word)[] Nutrients =
        {
            Nutrient("ENERGY", "calories", false, @"(?:kilo)?calor(?:ies|ie|ic)|energy|kcals?"),
            Nutrient("PROTEIN", "protein", true, "proteins?"),
            Nutrient("CARBOHYDRATE", "carbohydrate", false, "carbs?|carbohydrates?"),
            Nutrient("FAT_TOTAL", "fat", false, "fats?"),
            Nutrient("FIBER_DIETARY", "fiber", true, "fib(?:er|re)s?"),
            Nutrient("SUGARS_TOTAL", "sugars", false, "(?<!blood )sugars?"),
            Nutrient("VIT_A_RAE", "vitamin A", true, "vitamin a"),
            Nutrient("THIAMINE", "thiamine", true, "thiamine?|vitamin b ?1"),
            Nutrient("RIBOFLAVIN", "riboflavin", true, "riboflavin|vitamin b ?2"),
            Nutrient("NIACIN", "niacin", true, "niacin|vitamin b ?3"),
            Nutrient("VIT_B6", "vitamin B6", true, "(?:vitamin )?b ?6"),
            Nutrient("FOLATE", "folate", true, "folates?|folic acid|vitamin b ?9"),
            Nutrient("VIT_B12", "vitamin B12", true, "(?:vitamin )?b ?12"),
            Nutrient("VIT_C", "vitamin C", true, "vitamin c"),
            Nutrient("VIT_D", "vitamin D", true, "vitamin d"),
            Nutrient("VIT_E", "vitamin E", true, "vitamin e"),
            Nutrient("VIT_K", "vitamin K", true, "vitamin k"),
            Nutrient("CALCIUM", "calcium", true, "calcium"),
            Nutrient("IRON", "iron", true, "iron"),
            Nutrient("MAGNESIUM", "magnesium", true, "magnesium"),
            Nutrient("PHOSPHORUS", "phosphorus", true, "phosphorus"),
            Nutrient("POTASSIUM", "potassium", true, "potassium"),
            Nutrient("SODIUM", "sodium", false, "sodium|salt"),
            Nutrient("ZINC", "zinc", true, "zinc"),
            Nutrient("COPPER", "copper", true, "copper"),
            Nutrient("MANGANESE", "manganese", true, "manganese"),
            Nutrient("SELENIUM", "selenium", true, "selenium")
        };

        private static readonly Regex More = Rx(@"\b(high(er|est)?|more|most|rich(er|est)?|lots?|plenty|good|best|top|great(er|est)?|increase|enough)\b");

        private static readonly Regex Less = Rx(@"\b(low(er|est)?|less|least|fewe(r|st)|little|reduced?|without|light(er)?|no)\b");

        private static readonly Regex LimitWords = Rx(
            @"\b(?<max>under|below|less than|fewer than|at most|up to|no more than|maximum|max)\s+(?<n>\d+(?:\.\d+)?)\s*(?<unit>kcals?|calories|cal|mg|mcg|µg|μg|grams?|g)\b|" +
            @"\b(?<min>over|above|more than|at least|minimum|min)\s+(?<n>\d+(?:\.\d+)?)\s*(?<unit>kcals?|calories|cal|mg|mcg|µg|μg|grams?|g)\b");

        private static readonly Regex Alternative = Rx(@"\b(alternatives?|substitutes?|substitution|swap(s|ped)?|replace(ment|s|d)?|instead of|in place of|other than|healthier than|better than|something (like|similar))\b");

        private static readonly Regex Compare = Rx(@"\b(compar\w*|versus|vs|differences? between)\b");

        private static readonly Regex EarlierFood = Rx(@"\b(it|its|this|that|they|them|their|these|those|both|the same)\b");

        private static readonly Regex PluralFoods = Rx(@"\bfoods\b");

        private static readonly Regex Several = Rx(@"\b(foods|which|list|show|find|search|sources|options|examples)\b");

        private static readonly Regex Everything = Rx(@"\b(which|what|all|list|show|available)\b.*\bfoods\b");

        // A person's illness, or food as a cure. General words like "healthy" are not in here.
        private static readonly Regex Medical = Rx(
            @"\b(cures?|curing|treats?|treating|treatment|heals?|healing|remed(y|ies)|revers(e|es|ing)|get rid of|diagnos\w*|symptoms?|patients?)\b|" +
            @"\b(diabet\w*|prediabet\w*|blood sugar|hypertension|blood pressure|bp|cholesterol|kidneys?|renal|liver|cancer|tumou?rs?|thyroid|an(a)?emi\w*|pcos|pcod|gout|uric acid|ulcers?|arthritis|asthma|heart (disease|attack|problems?|condition)|stroke|allerg\w*|intoleran\w*|celiac|coeliac|epilepsy|infections?|pregnan\w*|breast[- ]?feeding|medicines?|medications?|warfarin|blood thinners?)\b");

        private static readonly HashSet<string> SmallWords = new HashSet<string>
        {
            "and", "or", "the", "of", "with", "other", "food", "product", "raw", "cooked", "boiled", "roasted", "fried", "dried", "fresh", "whole", "ripe", "green", "red", "white", "black", "yellow", "brown"
        };

        private FoodQuestion()
        {
        }

        /// <summary>The foods in the order of the question.</summary>
        public IReadOnlyList<FoodNutrition> Foods { get; private set; } = new FoodNutrition[0];

        /// <summary>Foods that fit a name equally well ("rice" when there are several) or only in part.</summary>
        public IReadOnlyList<FoodNutrition> Unclear { get; private set; } = new FoodNutrition[0];

        public string CategorySlug { get; private set; }

        public string CategoryName { get; private set; }

        public IReadOnlyList<NutrientWish> Wishes { get; private set; } = new NutrientWish[0];

        public IReadOnlyList<NutrientLimit> Limits { get; private set; } = new NutrientLimit[0];

        public bool WantsAlternatives { get; private set; }

        /// <summary>Also true when only one of the two foods is known.</summary>
        public bool WantsComparison { get; private set; }

        /// <summary>Asks for foods by a nutrient or a category, or for all foods.</summary>
        public bool WantsList { get; private set; }

        public bool IsMedical { get; private set; }

        public static FoodQuestion Read(string text, IReadOnlyList<FoodNutrition> foods, IReadOnlyList<string> earlierFoods)
        {
            text = (text ?? string.Empty).Replace('\n', ' ').Replace("-", " ");
            var tokens = Tokens(text);
            var used = new bool[tokens.Count];
            var result = new FoodQuestion
            {
                WantsAlternatives = Alternative.IsMatch(text),
                WantsComparison = Compare.IsMatch(text),
                IsMedical = Medical.IsMatch(text),
                Wishes = ReadWishes(text)
            };
            result.Limits = ReadLimits(text, result.Wishes);

            var found = FindFoods(tokens, used, foods, out var unclear);
            if (EarlierFood.IsMatch(text) && unclear.Count == 0 && (found.Count == 0 && !PluralFoods.IsMatch(text) || found.Count == 1 && result.WantsComparison))
            {
                // "It" comes first: "compare it with spinach". Foods that are no longer public are not found.
                var before = earlierFoods.Select(s => foods.FirstOrDefault(f => f.Slug == s)).Where(f => f != null && !found.Contains(f));
                found = before.Take(found.Count == 0 ? 2 : 1).Concat(found).ToList();
            }

            result.Foods = found;

            // The category with most of its words in the question: "fruits" is Fruits, "dry fruits" is Dry
            // Fruits and Nuts. Nutrient words do not count, so "protein" does not mean Protein Foods.
            var free = tokens.Where((t, i) => !used[i]).ToList();
            var category = foods.Select(f => new { f.CategorySlug, f.CategoryName }).Distinct()
                .Select(c => new { c.CategorySlug, c.CategoryName, Words = Tokens(c.CategoryName).Where(w => w.Length > 2 && !SmallWords.Contains(w) && CodesIn(w).Count == 0).ToList() })
                .Where(c => c.Words.Intersect(free).Any())
                .OrderByDescending(c => c.Words.Intersect(free).Count()).ThenBy(c => c.Words.Count).FirstOrDefault();
            result.CategorySlug = category?.CategorySlug;
            result.CategoryName = category?.CategoryName;
            result.WantsList = result.Limits.Count > 0
                || category != null && (result.Wishes.Count == 0 || result.Wishes.Any(w => w.IsExplicit) || Several.IsMatch(text))
                || result.Wishes.Count > 0 && Several.IsMatch(text)
                || result.Wishes.Count == 0 && Everything.IsMatch(text);
            result.Unclear = found.Count > 0 || unclear.Count > 0 || result.WantsList ? unclear : WithSimilarName(tokens, foods);
            return result;
        }

        /// <summary>The longest names first, so "Almond milk" is not also read as "Almond".</summary>
        private static List<FoodNutrition> FindFoods(IReadOnlyList<string> tokens, bool[] used, IReadOnlyList<FoodNutrition> foods, out List<FoodNutrition> unclear)
        {
            var names = foods.SelectMany(f => NamesOf(f).SelectMany(Variants).Select(n => new { Food = f, Words = Tokens(n) }))
                .Where(n => n.Words.Count > 0).GroupBy(n => string.Join(" ", n.Words)).OrderByDescending(g => g.First().Words.Count).ToList();
            var found = new List<(int At, FoodNutrition Food)>();
            unclear = new List<FoodNutrition>();
            foreach (var name in names)
            {
                var words = name.First().Words;
                for (var at = 0; at + words.Count <= tokens.Count; at++)
                {
                    if (!words.Select((w, i) => !used[at + i] && tokens[at + i] == w).All(ok => ok))
                    {
                        continue;
                    }

                    for (var i = 0; i < words.Count; i++)
                    {
                        used[at + i] = true;
                    }

                    // The full name wins over a shortened one that several foods share.
                    var same = name.Select(n => n.Food).Distinct().ToList();
                    var exact = same.Where(f => string.Join(" ", Tokens(f.Name)) == name.Key).ToList();
                    same = exact.Count == 1 ? exact : same;
                    if (same.Count == 1)
                    {
                        found.Add((at, same[0]));
                    }
                    else
                    {
                        unclear.AddRange(same);
                    }
                }
            }

            unclear = unclear.Distinct().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return found.OrderBy(f => f.At).Select(f => f.Food).Distinct().ToList();
        }

        /// <summary>One word of a longer name: "gram" for "Green gram", but not the gram of "100 gram" or "how many grams".</summary>
        private static IReadOnlyList<FoodNutrition> WithSimilarName(IReadOnlyList<string> tokens, IReadOnlyList<FoodNutrition> foods)
        {
            var words = tokens.Where((t, i) => t.Length > 3 && !SmallWords.Contains(t) && !(t == "gram" && i > 0 && (tokens[i - 1] == "many" || char.IsDigit(tokens[i - 1][0])))).ToList();
            return foods.Where(f => NamesOf(f).Any(n => Tokens(n).Intersect(words).Any())).ToList();
        }

        private static IEnumerable<string> NamesOf(FoodNutrition food) => new[] { food.Name }.Concat(food.OtherNames).Concat(food.Transliterations);

        /// <summary>"Green gram (moong)" is also known as "Green gram" and "moong", "Rice, raw" as "Rice".</summary>
        private static IEnumerable<string> Variants(string name)
        {
            yield return name;
            var parts = name.Split('(', ')', ',', '/').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            foreach (var part in parts.Skip(parts.Count > 1 ? 0 : 1).Where((p, i) => i == 0 || name.IndexOf('(') >= 0 || name.IndexOf('/') >= 0))
            {
                if (!SmallWords.Contains(part.ToLowerInvariant()))
                {
                    yield return part;
                }
            }
        }

        private static IReadOnlyList<NutrientWish> ReadWishes(string text)
        {
            var wishes = new List<(int At, NutrientWish Wish)>();
            foreach (var nutrient in Nutrients)
            {
                var match = nutrient.Word.Match(text);
                if (!match.Success)
                {
                    continue;
                }

                // The nearest word before it in the same part of the sentence, or "protein rich", "fat free" after it.
                var before = Regex.Match(text.Substring(0, match.Index), @"[^,;.?!]{0,30}$").Value;
                var more = More.Matches(before).Cast<Match>().LastOrDefault()?.Index ?? -1;
                var less = Less.Matches(before).Cast<Match>().LastOrDefault()?.Index ?? -1;
                var after = Regex.Match(text.Substring(match.Index + match.Length), @"^\s+(?:(rich|dense)|(free))\b", Options);
                more = after.Groups[1].Success ? int.MaxValue : more;
                less = after.Groups[2].Success ? int.MaxValue : less;
                wishes.Add((match.Index, new NutrientWish
                {
                    Code = nutrient.Code,
                    Label = nutrient.Label,
                    WantsMore = more == less ? nutrient.WantsMore : more > less,
                    IsExplicit = more != less
                }));
            }

            return wishes.OrderBy(w => w.At).Select(w => w.Wish).ToList();
        }

        private static IReadOnlyList<NutrientLimit> ReadLimits(string text, IReadOnlyList<NutrientWish> wishes)
        {
            var limits = new List<NutrientLimit>();
            foreach (Match match in LimitWords.Matches(text))
            {
                var unit = match.Groups["unit"].Value.ToLowerInvariant();
                unit = unit.StartsWith("k") || unit.StartsWith("c") ? "kcal" : unit.StartsWith("g") ? "g" : unit == "mg" ? "mg" : "µg";

                // "10 g of protein": the nutrient right after the amount, or the only one in the question.
                var after = text.Substring(match.Index + match.Length);
                var next = Nutrients.FirstOrDefault(n => Regex.IsMatch(after, @"^\s+(?:of\s+)?(?:" + n.Word + ")", Options));
                var others = wishes.Where(w => w.Code != "ENERGY").ToList();
                var code = unit == "kcal" ? "ENERGY" : next.Code ?? (others.Count == 1 ? others[0].Code : null);
                if (code != null && decimal.TryParse(match.Groups["n"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                {
                    limits.Add(new NutrientLimit { Code = code, Label = LabelOf(code), Amount = amount, Unit = unit, IsMaximum = match.Groups["max"].Success });
                }
            }

            return limits;
        }

        internal static IReadOnlyList<string> CodesIn(string text) => Nutrients.Where(n => n.Word.IsMatch(text)).Select(n => n.Code).ToList();

        /// <summary>Null for a nutrient that questions cannot name.</summary>
        internal static string LabelOf(string code) => Nutrients.FirstOrDefault(n => n.Code == code).Label;

        /// <summary>Lower case words without accents, each in the singular.</summary>
        private static IReadOnlyList<string> Tokens(string text)
        {
            return Regex.Matches(TextNormalizer.FoldForSearch(text) ?? string.Empty, @"[\p{L}\p{M}\p{Nd}]+").Cast<Match>().Select(m => Singular(m.Value)).ToList();
        }

        private static string Singular(string word)
        {
            if (word.Length < 4 || !word.EndsWith("s", StringComparison.Ordinal) || word.EndsWith("ss", StringComparison.Ordinal))
            {
                return word;
            }

            return word.EndsWith("ies", StringComparison.Ordinal) ? word.Substring(0, word.Length - 3) + "y"
                : Regex.IsMatch(word, "(o|ch|sh|x|ss)es$") ? word.Substring(0, word.Length - 2)
                : word.Substring(0, word.Length - 1);
        }

        private static (string, string, bool, Regex) Nutrient(string code, string label, bool wantsMore, string word) => (code, label, wantsMore, Rx(@"\b(?:" + word + @")\b"));

        private static Regex Rx(string pattern) => new Regex(pattern, Options);
    }
}
