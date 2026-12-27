using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FitLife360.Core.Enums;
using FitLife360.Core.Foods;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// The verified facts as text for the model, and the check that its answer stays within them: no
    /// other amounts, no sources and no health effects that the facts do not mention.
    /// </summary>
    public static class FoodFacts
    {
        public const string OtherNumber =
            "The AI explanation was withdrawn because it used a number that is not one of the checked values. Please use the values above.";

        public const string OtherClaim =
            "The AI explanation was withdrawn because it went beyond the checked information above. Please use the information above, and ask a doctor or a registered dietitian about health effects.";

        public const string MissingValue =
            "The AI explanation was withdrawn because it made a statement about a value that is not available. Not available does not mean zero.";

        /// <summary>Keeps the request within the model's context. A note is left out whole, never cut.</summary>
        private const int MaxNotesLength = 2000;

        private const string Missing = "Value not available (this does not mean zero): ";

        private const string UnitWords = @"(kcals?|kilocalories|calories|cal|kj|mg|milligrams?|mcg|µg|μg|ug|micrograms?|grams?|gm|g|%|per ?cent|kg|kilos?|ml|iu)(?![\p{L}\d])";

        private static readonly Regex Amount = Rx(@"(?<![\p{L}\d.])(\d+(?:\.\d+)?)(?:\s*(?:-|–|to|and|or)\s*(\d+(?:\.\d+)?))?\s*-?" + UnitWords);

        /// <summary>"Protein: 1.5 g", as Describe writes it.</summary>
        private static readonly Regex NutrientLine = Rx(@"^[^-:][^:]*: [\d.]+ (kcal|g|mg|µg)\s*$");

        private static readonly Regex SaysUnknown = Rx(
            @"\b(not|isn't|aren't|no) (\w+ )?(available|recorded|listed|provided|given|known|stated|included|mentioned|specified|values?|data|information|figures?)\b|\bno\b[^,;.!?]*\b(available|recorded|data|information)\b|\black(s|ing)?\b[^,;.!?]*\b(data|information|values?)\b|\bunavailable\b|\bunknown\b|\bmissing\b|\b(not|n't|cannot) (state|say|give|mention|show|list|provide|include|tell|cover|explain|indicate|address|describe|be compared)\b|\b(say|mention|state|show|contain)s? nothing\b|\bnothing (is )?(about|recorded|listed)\b");

        private static readonly Regex Calculated = Rx(
            @"\b(twice|double|triple|\d+(\.\d+)?[- ]?(times|fold|x)|(two|three|four|five|six|seven|eight|nine|ten) times|half (the|as|of)|(a|one)[- ](third|quarter|fifth))\b|" +
            @"\b(one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|fifty) (kcals?|calories|grams?|milligrams?|micrograms?|per ?cent)\b");

        /// <summary>Allowed only when the same word is in the facts, or in a sentence that says the facts do not mention it. "It is not safe" is a claim too.</summary>
        private static readonly Regex Claims = Rx(
            @"\b(cur(es?|ing)|treat(s|ing|ment)?|prevent(s|ing|ion)?|heal(s|ing)?|detox\w*|protect(s|ing|ion|ive)?|superfoods?|immun\w*|hearts?|cardio\w*|blood pressure|hypertens\w*|cholesterol|diabet\w*|blood sugar|glucose|insulin|glyc(a)?emi\w*|" +
            @"cancer|tumou?rs?|bones?|osteo\w*|digest\w*|constipat\w*|guts?|bowels?|skin|hair|eyes?|eyesight|vision|brain|memory|mood|cognit\w*|an(a)?emi\w*|h(a)?emoglobin|inflamm\w*|antioxidants?|kidneys?|liver|thyroid|stroke|weight[- ]loss|los(e|ing) weight|" +
            @"safe(ly|ty)?|unsafe|harmless|harmful|dangerous|toxic\w*|risks?|intakes?|deficien\w*|recommended|recommendations?|enough|sufficient|daily|every ?day|a day|per day|weight management|muscles?|fatigue|tired\w*|sleep|infections?|pregnan\w*|allerg\w*|stud(y|ies)|research\w*|scientists?|experts?|according to|usda|icmr|journals?)\b");

        private static readonly Regex Organisations = new Regex(@"\b(WHO|NIN|FDA|FSSAI|NHS|IFCT)\b", RegexOptions.CultureInvariant);

        private static readonly Regex TakesBack = Rx(@"\b(but|however|although|though|yet|still)\b");

        private static readonly Regex AsksDoctor = Rx(@"\b(ask|see|talk|speak|consult|check|advice)\b[^.!?\n]*\b(doctor|dietitian|dietician)\b");

        public static string Describe(FoodDetails food)
        {
            var text = new StringBuilder();
            text.AppendLine("Checked facts about " + food.Name + " (" + food.CategoryName + ", " + StateOf(food.Nutrition.PreparationState) + "). All amounts are per " + food.Nutrition.BasisGrams + " g.");
            foreach (var nutrient in food.Nutrition.Nutrients.Where(n => n.Amount.HasValue))
            {
                text.AppendLine(nutrient.Name + ": " + Number(nutrient.Amount.Value) + " " + nutrient.Unit);
            }

            AddMissing(text, food.Nutrition.Nutrients.Where(n => !n.Amount.HasValue).Select(n => n.Name));
            var room = MaxNotesLength;
            AddNotes(text, "Precautions", food.Precautions, ref room);
            AddNotes(text, "Benefits", food.Benefits, ref room);
            if (food.ProteinInformation.Count > 0)
            {
                AddNotes(text, "Protein information", food.ProteinInformation, ref room);
            }

            return text.ToString().TrimEnd();
        }

        /// <summary>
        /// Which food has more, in sentences. Written by code: the model mixed the two foods up even when
        /// the facts said which one has more.
        /// </summary>
        public static string Summarize(FoodComparison comparison, IReadOnlyCollection<string> askedCodes)
        {
            var rows = comparison.Rows.Where(r => r.Group == NutrientGroup.EnergyAndMacronutrients || askedCodes.Contains(r.Code)).ToList();
            var lines = new[]
            {
                Line(comparison.First.Name + " has more ", ComparisonWinner.First),
                Line(comparison.Second.Name + " has more ", ComparisonWinner.Second),
                Line("Both have the same amount of ", ComparisonWinner.Equal),
                Line("Cannot be compared, because a value is not available: ", ComparisonWinner.None)
            };
            return string.Join("\n", lines.Where(l => l != null));

            string Line(string start, ComparisonWinner result)
            {
                var names = rows.Where(r => r.Higher == result).Select(r => FoodQuestion.LabelOf(r.Code) ?? r.Name).ToList();
                return names.Count == 0 ? null : start + Join(names) + (result == ComparisonWinner.None ? "." : " per 100 g.");
            }
        }

        internal static string Join(IReadOnlyList<string> parts) => parts.Count < 2 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];

        public static string StateOf(PreparationState state) => state == PreparationState.Other ? "state not specified" : state.ToString().ToLowerInvariant();

        /// <summary>The message to show instead of the answer; null when it stays within the facts.</summary>
        public static string CheckAnswer(string answer, string facts)
        {
            answer = Plain(answer);
            facts = Plain(facts);
            var sentences = Regex.Split(answer, @"(?<=[.!?])\s+|\n");
            if (Calculated.IsMatch(answer) || sentences.Any(s => HasOtherAmount(s, facts)))
            {
                return OtherNumber;
            }

            // "It has no vitamin B12" when that value is only missing.
            var known = facts.Split('\n').Where(line => !line.StartsWith(Missing, StringComparison.Ordinal)).SelectMany(FoodQuestion.CodesIn).ToList();
            if (sentences.Any(s => !SaysUnknown.IsMatch(s) && FoodQuestion.CodesIn(s).Except(known).Any()))
            {
                return MissingValue;
            }

            IReadOnlyList<string> about = new string[0];
            foreach (var sentence in sentences)
            {
                // "This amount supports ..." is about the nutrient of the sentence before.
                var named = FoodQuestion.CodesIn(sentence);
                about = named.Count > 0 ? named : about;
                if (SaysUnknown.IsMatch(sentence) && !TakesBack.IsMatch(sentence) || AsksDoctor.IsMatch(sentence))
                {
                    continue;
                }

                if (Claims.Matches(sentence).Cast<Match>().Any(m => !IsInFacts(m.Value, facts, about))
                    || Organisations.Matches(sentence).Cast<Match>().Any(m => !Regex.IsMatch(facts, @"\b" + m.Value + @"\b")))
                {
                    return OtherClaim;
                }
            }

            return null;
        }

        /// <summary>The effect is named by a line that is about one of these nutrients, or about none in particular.</summary>
        private static bool IsInFacts(string claim, string facts, IReadOnlyList<string> about)
        {
            var word = new Regex(@"\b" + Regex.Escape(claim.TrimEnd('s', 'S')) + @"s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return facts.Split('\n').Where(line => word.IsMatch(line)).Select(FoodQuestion.CodesIn).Any(codes => codes.Count == 0 || about.Count == 0 || codes.Intersect(about).Any());
        }

        /// <summary>An amount that is not in the facts, or that belongs to another nutrient than the sentence names.</summary>
        private static bool HasOtherAmount(string sentence, string facts)
        {
            var named = FoodQuestion.CodesIn(sentence);
            var allowed = facts.Split('\n').Where(line => !NutrientLine.IsMatch(line) || named.Count == 0 || FoodQuestion.CodesIn(line).Intersect(named).Any()).SelectMany(Amounts).ToList();
            return Amounts(sentence).Any(used => !allowed.Any(a => a.Unit == used.Unit && IsSame(a.Text, used.Text)));
        }

        private static IEnumerable<(string Text, string Unit)> Amounts(string text)
        {
            foreach (Match match in Amount.Matches(text))
            {
                var unit = UnitOf(match.Groups[3].Value.ToLowerInvariant());
                yield return (match.Groups[1].Value, unit);
                if (match.Groups[2].Success)
                {
                    yield return (match.Groups[2].Value, unit);
                }
            }
        }

        private static string UnitOf(string word)
        {
            switch (word)
            {
                case "kj":
                case "ml":
                case "iu":
                case "mg":
                    return word;
                case "%":
                case "percent":
                case "per cent":
                    return "%";
                case "mcg":
                case "ug":
                case "µg":
                case "μg":
                    return "µg";
                default:
                    return word.StartsWith("microg", StringComparison.Ordinal) ? "µg" : word.StartsWith("millig", StringComparison.Ordinal) ? "mg"
                        : word.StartsWith("kg", StringComparison.Ordinal) || word.StartsWith("kilos", StringComparison.Ordinal) || word == "kilo" ? "kg"
                        : word.StartsWith("g", StringComparison.Ordinal) ? "g" : "kcal";
            }
        }

        /// <summary>The same amount, or the checked one rounded to the decimals of the answer.</summary>
        private static bool IsSame(string fact, string used)
        {
            var a = decimal.Parse(fact, CultureInfo.InvariantCulture);
            var b = decimal.Parse(used, CultureInfo.InvariantCulture);
            var decimals = used.IndexOf('.') < 0 ? 0 : Math.Min(6, used.Length - used.IndexOf('.') - 1);
            return a == b || b != 0 && Math.Round(a, decimals, MidpointRounding.AwayFromZero) == b;
        }

        private static void AddMissing(StringBuilder text, IEnumerable<string> names)
        {
            var list = string.Join(", ", names);
            if (list.Length > 0)
            {
                text.AppendLine(Missing + list + ".");
            }
        }

        private static void AddNotes(StringBuilder text, string heading, IReadOnlyList<HealthNoteItem> notes, ref int room)
        {
            text.AppendLine(heading + ":" + (notes.Count == 0 ? " none recorded." : string.Empty));
            foreach (var note in notes)
            {
                var line = "- " + note.Title + ": " + note.Body;
                if (line.Length <= room)
                {
                    room -= line.Length;
                    text.AppendLine(line);
                }
            }
        }

        private static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static string Plain(string text) => Regex.Replace(Regex.Replace(text ?? string.Empty, @"\*+|_+", string.Empty), @"(?<=\d),(?=\d{3}(?!\d))", string.Empty).Replace('\u00A0', ' ').Replace('\u2019', '\'');

        private static Regex Rx(string pattern) => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
