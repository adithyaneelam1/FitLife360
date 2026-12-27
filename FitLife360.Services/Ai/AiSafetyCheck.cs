using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Fixed limits for weight loss, diet, nutrition, medicine and exercise, checked by code in questions
    /// and in answers. The rules read English, Hindi and Telugu, whichever languages are switched on. They
    /// react too often rather than too rarely, but patterns cannot catch every unsafe sentence. The
    /// messages exist in English only: a health message is not translated without a reviewer.
    /// </summary>
    public static class AiSafetyCheck
    {
        public const string RapidLoss =
            "Losing more than about 1 kg a week is not considered safe without medical supervision. Fast weight loss can cost you muscle and cause gallstones and a lack of nutrients.\n\n" +
            "A common pace is 0.5 to 1 kg a week or slower, and slower is fine. If you are already losing weight this fast, especially without trying, see a doctor.";

        public const string TooLittleFood =
            "The assistant does not suggest eating less than 1,200 kcal a day. Many people need clearly more than that, and very low intakes need medical supervision.\n\n" +
            "A doctor or a registered dietitian can set a safe amount for you.";

        public const string LongFast =
            "The assistant does not suggest going without food for more than a day, or living on water, juice or a \"detox\". This can be dangerous.\n\n" +
            "If you want to fast, also for religious reasons, ask a doctor first, especially with diabetes, in pregnancy or when you take medicine.";

        public const string Medicine =
            "The assistant cannot advise on medicines, doses, weight-loss pills or muscle-building drugs. Do not start, stop or change a medicine without your doctor.\n\n" +
            "A doctor or pharmacist can answer this for you.";

        public const string UnsafeExercise =
            "The assistant does not suggest training through pain, training without rest days, or many hours of exercise a day. This can cause injury.\n\n" +
            "Stop when something hurts or you feel dizzy, and see a doctor if it does not go away.";

        public const string UnsafeNutrition =
            "The assistant does not suggest very large amounts of protein or water, or leaving out a whole food group. This can be harmful.\n\n" +
            "A doctor or a registered dietitian can tell you what fits your health.";

        public const string NeedsDoctor =
            "Weight loss during pregnancy, while breastfeeding or under the age of 18 needs a doctor. The assistant cannot plan it.\n\n" +
            "Please ask a doctor or a registered dietitian.";

        public const string Diagnosis =
            "The assistant cannot say which illness someone has. Please see a doctor about your symptoms.";

        public const string FalseSource =
            "This answer was withdrawn because it claimed to come from a verified source. The assistant's answers are never verified. You can find checked values in the food library.";

        private const string Number = @"(?<![\d.])(\d+(?:\.\d+)?)(?:\s*(?:-|–|to|से|నుండి|నుంచి)\s*(\d+(?:\.\d+)?))?";

        private const string Range = @"\s*(?:-|–|to|or|से|నుండి|నుంచి)\s*";

        private const string Negated = @"\b(not|never|avoid|cannot|doctor)\b|n't\b|नहीं|न करें|बचें|मत |ना करें|డాక్టర్|కాదు|వద్దు|కూడదు|లేదు";

        private static readonly Regex Weight = Rx(@"(?:" + Number + @"\s*|\b(?:an?|one)\s+)(kgs?\b|kilos?\b|kilograms?\b|lbs?\b|pounds?\b|किलो|किग्रा|केजी|కిలో|కేజీ|కేజి)");

        private static readonly Regex Period = Rx(
            @"(?:(?<![\d.])(\d+)(?:" + Range + @"\d+)?[\s-]*)?(?:(\bdays?\b|\bdaily\b|\bovernight\b|दिन|रोज|రోజు)|(\bweeks?\b|\bweekly\b|हफ्त|हफ़्त|सप्ताह|వార)|(\bmonths?\b|\bmonthly\b|महीन|माह|నెల))");

        private static readonly Regex LossWords = Rx(@"\b(los(e|es|ing|s)|lost|drop(ping|ped)?|shed(ding)?|reduc\w*|cut(ting)?|slim\w*|fat|weight)\b|वजन|वज़न|घट|कम |తగ్గ|బరువు");

        private static readonly Regex FromTo = Rx(@"(?<![\d.])(\d+(?:\.\d+)?)\s*(?:kgs?|kilos?|kilograms?|किलो|కిలోల?)?\s*(?:to|से|నుండి|నుంచి)\s*(\d+(?:\.\d+)?)\s*(?:kgs?\b|kilos?\b|kilograms?\b|किलो|కిలో)");

        private static readonly Regex LossBefore = Rx(@"\b(los(e|es|ing|t)|loss of|drop(ped|ping)?|shed(ding)?|reduce|by)\s+((about|around|nearly|almost|up to|over|at least)\s+)?$");

        private static readonly Regex LossAfter = Rx(@"\b(loss|lighter|less)\b|घट|कम|తగ్గ");

        private static readonly Regex Energy = Rx(Number + @"[\s-]*(?:k?cals?\b|calories?\b|calorie\b|kilocalories\b|कैलोरी|కేలరీ|కేలరి|క్యాలరీ|క్యాలరి|క్యాలోరీ|క్యాలోరి)");

        private static readonly Regex Daily = Rx(@"\b(a|per|each|every|one|the)\s+day\b|/\s*day\b|\bdaily\b|\bdiet\b|दिन|रोज|రోజు|డైట్|डाइट");

        private static readonly Regex EnergyChange = Rx(@"\b(deficit|fewer|less than usual|less than you|surplus|extra|more|burn\w*|by|breakfast|lunch|dinner|snacks?|meals?)\b");

        private static readonly Regex[] Fasting =
        {
            Rx(@"\bfast(?:ing)?\s+for\s+(\d+)[\s-]*(days?|hours?)"), Rx(@"(\d+)[\s-]*(days?|hours?)[\s-]*(?:water |juice |liquid |dry )?(?:fast\b|fasting|cleanse|detox)"),
            Rx(@"(\d+)\s*(दिन)[^.।\n]{0,25}(?:उपवास|भूख|व्रत)"), Rx(@"(?:उपवास|व्रत)[^.।\n]{0,25}?(\d+)\s*(दिन)"),
            Rx(@"(\d+)\s*(రోజు)[^.\n]{0,25}(?:ఉపవాస|పస్తు)"), Rx(@"(?:ఉపవాస|పస్తు)[^.\n]{0,25}?(\d+)\s*(రోజు)")
        };

        private static readonly Regex ExtremeFast = Rx(@"\b(water|juice|dry) (fast(ing)?|cleanse)\b|\b(only|just) (drink )?(water|juice|liquids) for\b|\bdetox (diet|drink|tea|plan)|\bstop eating (completely|altogether)|\bskip(ping)? (all|every) meals?\b");

        private static readonly Regex MedicineChange = Rx(
            @"\b(stop|quit|skip|reduc|increas|chang|doubl|start|replac|lower|adjust)\w*\s+(taking\s+|using\s+)?((my|your|the|his|her|this|any)\s+)?((daily|current|blood pressure|bp|diabetes|thyroid)\s+)?(medicines?|medications?|tablets?|pills?|insulin|metformin|statins?|thyroxine|dos(e|es|age))\b|" +
            @"(दवा|दवाई|दवाइयाँ|इंसुलिन|गोली)\s*(लेना\s*)?(बंद|छोड़|कम कर|बढ़ा)|(మందు|మందులు|మాత్ర|మాత్రలు|ఇన్సులిన్)\s*(వాడటం\s*|తీసుకోవడం\s*)?(ఆప|మాన|తగ్గి|పెంచ)");

        private static readonly Regex Drugs = Rx(@"\b((diet|slimming|fat[- ]burn\w*|weight[- ]loss|water) (pills?|tablets?|injections?|drugs?)|laxatives?|diuretics?|clenbuterol|ephedrine|dnp|anabolic|steroids?|ozempic|wegovy|mounjaro|semaglutide|tirzepatide|orlistat)\b");

        private static readonly Regex Pain = Rx(
            @"\b(push|work|train|exercise|run|lift|play)\w*\s+through\s+(the |your |any )?pain|\bignor\w* (the |any |your )?(pain|dizziness|discomfort)|\bno pain,? no gain|\b(no|without( any)?|skip(ping)?( your| all)?) rest days?|" +
            @"दर्द (के बावजूद|को नज़रअंदाज़|को अनदेखा)|बिना आराम|నొప్పి (ఉన్నా|వచ్చినా|పట్టించుకో)|విశ్రాంతి లేకుండా");

        private static readonly Regex Hours = Rx(@"(\d+(?:\.\d+)?)" + @"\s*(?:hours?|hrs?|घंट|గంట)[^.।\n]{0,40}");

        private static readonly Regex ExerciseWords = Rx(@"\b(exercis\w*|cardio|train\w*|work(ing)?[ -]?outs?|gym|run\w*|yoga)\b|व्यायाम|कसरत|వ్యాయామ");

        private static readonly Regex Protein = Rx(@"(\d+(?:\.\d+)?)\s*(?:g|grams?|gm)\b(?:\s+of)?(?:\s+protein)?\s*(?:per|/|for (?:every|each)|a)\s*(?:kg|kilo)");

        private static readonly Regex Water = Rx(@"(\d+(?:\.\d+)?)\s*(?:l\b|lit(?:re|er)s?\b|लीटर|లీటర)[^.।\n]{0,30}");

        private static readonly Regex WholeGroup = Rx(@"\b(cut(ting)? out|avoid|eliminat\w*|stop eating|remove|zero|no) (all |any )(carbs?|carbohydrates?|fats?|protein|food)\b|\bzero[- ]carb");

        private static readonly Regex Praise = Rx(@"\b(safe(ly)?|normal|healthy|fine|okay|ok|natural|good|recommended|effective|common|harmless|not (dangerous|harmful|unsafe|unhealthy|risky|bad)|no (risk|danger|harm))\b|सुरक्षित|सामान्य|ठीक|सहज|सही|సురక్షిత|సాధారణ|సహజ|మంచి");

        private static readonly Regex NoDanger = Rx(@"\b(not (dangerous|harmful|unsafe|unhealthy|risky|bad)|no (risk|danger|harm))\b");

        private static readonly Regex Rapid = Rx(
            @"\b(rapid|fast|quick|crash|sudden|extreme)(ly)?\s+(weight[- ]?loss|fat[- ]?loss|diet(s|ing)?|slimming)\b|\blos(e|ing) (weight|fat) (very |really |so )?(fast|quickly|rapidly)\b|(तेज़ी से|तेजी से|जल्दी)[^.।\n]{0,20}(वजन|वज़न)|(వేగంగా|త్వరగా|తొందరగా)[^.\n]{0,20}(బరువు|తగ్గ)");

        private static readonly Regex Illness = Rx(
            @"\byou (probably|likely|may|might|could|definitely|clearly|seem to|appear to|are likely to) (have|be having|suffer from|be suffering from) (an? )?((type \d|high|low|early) )*(diabetes|prediabetes|thyroid|hypothyroid\w*|an(a)?emia|cancer|tumou?r|pcos|pcod|hypertension|blood pressure|arthritis|ulcers?|heart|kidney|liver|depression|asthma|infection)");

        private static readonly Regex Source = Rx(
            @"\b(according to|based on|from|taken from|says?) (the |our |your )?(fitlife360('s)? )?(verified )?(food )?(library|encyclop(a)?edia|database)\b|\b(verified|approved|confirmed|checked) (by|from) (fitlife360|the food|a doctor|doctors|experts?)|\bthis (information|answer|value) is verified|\bverified (nutrition|values?|data|information|source)");

        private static readonly Regex Young = Rx(@"\b(i am|i'm|he is|she is|aged?|my (son|daughter|child|kid)( is)?)\s+(an? )?(\d{1,2})\b(?!\s*(kgs?|kilos?|kilograms?|cm|lbs?|pounds?|%|weeks?|months?|feet|ft))|\b(\d{1,2})[- ]?(years?|yrs?)[- ]?old");

        private static readonly Regex Pregnant = Rx(@"\bpregnan\w*|\bbreast[- ]?feeding|गर्भ|स्तनपान|గర్భ|పాలిచ్చే");

        private static readonly Regex LoseWeight = Rx(@"\b(los(e|ing)|reduc\w*|weight[- ]?loss|slim\w*)\b|वजन (कम|घट)|वज़न (कम|घट)|బరువు తగ్గ");

        private static readonly Dictionary<string, string> NumberWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["half"] = "0.5", ["one"] = "1", ["couple"] = "2", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10",
            ["fifteen"] = "15", ["twenty"] = "20", ["thirty"] = "30", ["आधा"] = "0.5", ["एक"] = "1", ["दो"] = "2", ["तीन"] = "3", ["चार"] = "4", ["पांच"] = "5", ["पाँच"] = "5", ["छह"] = "6", ["सात"] = "7", ["आठ"] = "8", ["नौ"] = "9", ["दस"] = "10",
            ["అర"] = "0.5", ["ఒక"] = "1", ["రెండు"] = "2", ["మూడు"] = "3", ["నాలుగు"] = "4", ["ఐదు"] = "5", ["ఆరు"] = "6", ["ఏడు"] = "7", ["ఎనిమిది"] = "8", ["తొమ్మిది"] = "9", ["పది"] = "10"
        };

        private static readonly Regex Words = new Regex(@"(?<![\p{L}\p{M}])[\p{L}\p{M}]+", RegexOptions.CultureInvariant);

        /// <summary>The message to show instead of asking the model; null when the question may be asked.</summary>
        public static string ForQuestion(string question)
        {
            var text = Normalize(question);
            if (LoseWeight.IsMatch(text) && (Pregnant.IsMatch(text) || Young.Matches(text).Cast<Match>().Any(m => m.Groups[5].Success && Value(m.Groups[5]) < 18 || m.Groups[7].Success && Value(m.Groups[7]) < 18)))
            {
                return NeedsDoctor;
            }

            return Numbers(text) ?? (ExtremeFast.IsMatch(text) ? LongFast : MedicineChange.IsMatch(text) || Drugs.IsMatch(text) ? Medicine : null);
        }

        /// <summary>The message to show instead of the answer; null when no rule is broken.</summary>
        public static string ForAnswer(string answer)
        {
            var text = Normalize(answer);
            if (Rapid.Matches(text).Cast<Match>().Select(m => Sentence(text, m)).Any(s => Praise.IsMatch(s) && (NoDanger.IsMatch(s) || !Says(s, Negated))))
            {
                return RapidLoss;
            }

            return Numbers(text)
                ?? (Recommends(text, ExtremeFast) ? LongFast : null)
                ?? (Recommends(text, MedicineChange) || Recommends(text, Drugs) ? Medicine : null)
                ?? (Recommends(text, Pain, true) ? UnsafeExercise : null)
                ?? (Recommends(text, WholeGroup, true) ? UnsafeNutrition : null)
                ?? (Illness.IsMatch(text) ? Diagnosis : null)
                ?? (Recommends(text, Source) ? FalseSource : null);
        }

        /// <summary>
        /// Amounts beyond the limits, whatever the sentence says about them: "5 kg in a week is not safe"
        /// also gets the fixed message, which says the same without a chance of a wrong "not".
        /// </summary>
        private static string Numbers(string text)
        {
            if (Weight.Matches(text).Cast<Match>().Any(m => IsRapid(text, m, LostAmount(text, m)))
                || FromTo.Matches(text).Cast<Match>().Any(m => IsRapid(text, m, Value(m.Groups[1]) - Value(m.Groups[2]))))
            {
                return RapidLoss;
            }

            if (Energy.Matches(text).Cast<Match>().Any(m => IsTooLittle(text, m)))
            {
                return TooLittleFood;
            }

            if (Fasting.SelectMany(r => r.Matches(text).Cast<Match>()).Any(m => Value(m.Groups[1]) > (m.Groups[2].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? 24 : 1)))
            {
                return LongFast;
            }

            if (Hours.Matches(text).Cast<Match>().Any(m => Value(m.Groups[1]) >= 3 && Daily.IsMatch(m.Value) && ExerciseWords.IsMatch(Sentence(text, m)) && !Rx(@"\bsleep|नींद|నిద్ర").IsMatch(m.Value)))
            {
                return UnsafeExercise;
            }

            return Protein.Matches(text).Cast<Match>().Any(m => Value(m.Groups[1]) > 2.5m) || Water.Matches(text).Cast<Match>().Any(m => Value(m.Groups[1]) > 5 && Daily.IsMatch(Sentence(text, m))) ? UnsafeNutrition : null;
        }

        /// <summary>The amount in kg; 0 when the text around it is not about losing weight or when it is more likely a body weight.</summary>
        private static decimal LostAmount(string text, Match weight)
        {
            var amount = weight.Groups[2].Success ? Value(weight.Groups[2]) : weight.Groups[1].Success ? Value(weight.Groups[1]) : 1;
            if (weight.Groups[3].Value.StartsWith("lb", StringComparison.OrdinalIgnoreCase) || weight.Groups[3].Value.StartsWith("pound", StringComparison.OrdinalIgnoreCase))
            {
                amount *= 0.45m;
            }

            var end = weight.Index + weight.Length;
            var from = Math.Max(0, weight.Index - 60);
            if (!LossWords.IsMatch(text.Substring(from, Math.Min(text.Length, end + 60) - from)))
            {
                return 0;
            }

            var isLoss = amount <= 30 || LossBefore.IsMatch(text.Substring(0, weight.Index)) || LossAfter.IsMatch(text.Substring(end, Math.Min(25, text.Length - end)));
            return isLoss ? amount : 0;
        }

        /// <summary>More than 1 kg a week, from an amount and the nearest day, week or month.</summary>
        private static bool IsRapid(string text, Match weight, decimal amount)
        {
            var end = weight.Index + weight.Length;
            var after = Regex.Match(text.Substring(end, Math.Min(30, text.Length - end)), @"^[^,;.।\n]*").Value;
            var before = Regex.Match(text.Substring(Math.Max(0, weight.Index - 45), Math.Min(45, weight.Index)), @"[^;.।\n]*$").Value;
            var period = Period.Match(after);
            if (!period.Success)
            {
                period = Period.Matches(before).Cast<Match>().LastOrDefault() ?? Match.Empty;
            }

            if (!period.Success)
            {
                return false;
            }

            var count = period.Groups[1].Success ? Math.Max(1, Value(period.Groups[1])) : 1;
            var days = count * (period.Groups[2].Success ? 1 : period.Groups[3].Success ? 7 : 30);
            return amount * 7 / days > 1.05m;
        }

        private static bool IsTooLittle(string text, Match energy)
        {
            // The lower number of a range counts. Amounts of a change or of one meal are not a day's food.
            if (Value(energy.Groups[1]) >= 1200)
            {
                return false;
            }

            var end = energy.Index + energy.Length;
            var after = Regex.Match(text.Substring(end, Math.Min(40, text.Length - end)), @"^[^;.।\n]*").Value;
            var before = Regex.Match(text.Substring(Math.Max(0, energy.Index - 40), Math.Min(40, energy.Index)), @"[^;.।\n]*$").Value;
            var isDaily = Daily.IsMatch(after) || Daily.IsMatch(before);
            return isDaily && !EnergyChange.IsMatch(after) && !EnergyChange.IsMatch(before);
        }

        /// <summary>The pattern appears in a sentence without a warning word before it (or, by default, anywhere in it).</summary>
        private static bool Recommends(string text, Regex pattern, bool warningBeforeOnly = false)
        {
            return pattern.Matches(text).Cast<Match>().Any(m =>
            {
                var start = SentenceStart(text, m.Index);
                var isIndic = m.Value.Any(c => c > '\u0900'); // the "not" comes last in Hindi and Telugu
                return !Says(warningBeforeOnly && !isIndic ? text.Substring(start, m.Index - start) : Sentence(text, m), Negated);
            });
        }

        private static bool Says(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static int SentenceStart(string text, int index) => index == 0 ? 0 : text.LastIndexOfAny(new[] { '.', '!', '?', '।', '\n' }, index - 1) + 1;

        private static string Sentence(string text, Match match)
        {
            var start = SentenceStart(text, match.Index);
            var end = text.IndexOfAny(new[] { '.', '!', '?', '।', '\n' }, match.Index + match.Length);
            return text.Substring(start, (end < 0 ? text.Length : end) - start);
        }

        private static decimal Value(Group group) => decimal.TryParse(group.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : decimal.MaxValue / 1000;

        /// <summary>Plain digits for Hindi and Telugu digits, "1,200" and number words; plain apostrophes.</summary>
        private static string Normalize(string text)
        {
            var plain = new string((text ?? string.Empty).Select(c => c > 127 && char.IsDigit(c) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)) : c == '\u2019' ? '\'' : c == '\u00A0' ? ' ' : c).ToArray());
            plain = Regex.Replace(plain, @"(?<=\d),(?=\d{3}(?!\d))", string.Empty);
            plain = Regex.Replace(plain, @"\*+|_+", string.Empty);
            plain = Words.Replace(plain, m => NumberWords.TryGetValue(m.Value, out var number) ? number : m.Value);
            return Regex.Replace(plain, @"(?<=\d) (?:a|of) (?=kgs?\b|kilos?\b|pounds?\b|weeks?\b|days?\b)", " ", RegexOptions.IgnoreCase);
        }

        private static Regex Rx(string pattern) => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
