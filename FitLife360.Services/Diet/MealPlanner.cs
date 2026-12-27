using System;
using System.Collections.Generic;
using System.Linq;
using FitLife360.Core.Diet;
using FitLife360.Core.Entities.Tracking;
using FitLife360.Core.Enums;

namespace FitLife360.Services.Diet
{
    /// <summary>
    /// Chooses foods and works out amounts, without a database and without AI. It gets only foods the
    /// person may have. The limits per food keep a plan sensible; they are not recommended amounts.
    /// </summary>
    public static class MealPlanner
    {
        /// <summary>Within this share of the calorie goal a day counts as on target.</summary>
        public const decimal Tolerance = 0.1m;

        private const int Tries = 40;

        private enum Group
        {
            None,
            Fruit,
            Vegetable,
            Nuts,
            Grain,
            Dairy,
            Meat,
            Protein,
            Beverage
        }

        private static readonly Dictionary<string, Group> Groups = new Dictionary<string, Group>
        {
            { "fruits", Group.Fruit },
            { "vegetables", Group.Vegetable },
            { "dry-fruits-and-nuts", Group.Nuts },
            { "cereals-and-grains", Group.Grain },
            { "dairy-products", Group.Dairy },
            { "meat-and-seafood", Group.Meat },
            { "protein-foods", Group.Protein },
            { "beverages", Group.Beverage }
        };

        /// <summary>The parts of each meal; one food for each part.</summary>
        private static readonly Dictionary<MealType, Group[][]> Parts = new Dictionary<MealType, Group[][]>
        {
            { MealType.Breakfast, new[] { new[] { Group.Grain }, new[] { Group.Dairy, Group.Protein }, new[] { Group.Fruit } } },
            { MealType.Lunch, new[] { new[] { Group.Grain }, new[] { Group.Protein, Group.Meat }, new[] { Group.Vegetable }, new[] { Group.Dairy } } },
            { MealType.Snack, new[] { new[] { Group.Nuts }, new[] { Group.Fruit, Group.Beverage } } },
            { MealType.Dinner, new[] { new[] { Group.Grain }, new[] { Group.Protein, Group.Meat, Group.Dairy }, new[] { Group.Vegetable } } }
        };

        private static readonly Dictionary<MealType, double> Shares = new Dictionary<MealType, double>
        {
            { MealType.Breakfast, 0.25 },
            { MealType.Lunch, 0.35 },
            { MealType.Snack, 0.1 },
            { MealType.Dinner, 0.3 }
        };

        /// <summary>Amounts can only be worked out for a food that has its calories and every value with a goal.</summary>
        public static bool HasNeededValues(PlannerFood food, PlanGoals goals)
        {
            return food.CaloriesPer100g.HasValue
                && (goals.Protein == null || food.ProteinPer100g.HasValue)
                && (goals.Carbohydrate == null || food.CarbohydratePer100g.HasValue)
                && (goals.Fat == null || food.FatPer100g.HasValue);
        }

        /// <summary>Empty when no food can be used. The same seed gives the same plan.</summary>
        public static IReadOnlyList<PlannedFood> Create(IReadOnlyCollection<PlannerFood> foods, PlanGoals goals, int days, int seed)
        {
            var usable = Usable(foods, goals);
            var random = new Random(seed);
            var used = usable.ToDictionary(f => f.Id, f => 0);
            var plan = new List<PlannedFood>();
            for (var day = 0; day < days; day++)
            {
                IReadOnlyList<PlannedFood> best = new PlannedFood[0];
                var bestScore = double.MaxValue;
                for (var attempt = 0; attempt < Tries; attempt++)
                {
                    var chosen = DietRules.Meals.SelectMany(meal => Pick(usable, meal, random).Select(food => new PlannedFood(food, 0, meal, day))).ToList();
                    if (chosen.Count == 0)
                    {
                        break;
                    }

                    var score = Balance(chosen, new PlannedFood[0], goals, out var grams)
                        + chosen.GroupBy(c => c.Food.Id).Sum(g => 0.5 * (g.Count() - 1)) // twice on one day
                        + chosen.Sum(c => 0.1 * used[c.Food.Id]); // again on another day
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = WithGrams(chosen, grams);
                    }
                }

                plan.AddRange(best);
                foreach (var item in best)
                {
                    used[item.Food.Id]++;
                }
            }

            return plan;
        }

        /// <summary>Different ways to fill one meal, best first, without the foods in <paramref name="without"/>.</summary>
        /// <param name="restOfDay">The other meals of the day, so the whole day comes close to the goals.</param>
        public static IReadOnlyList<IReadOnlyList<PlannedFood>> SuggestMeals(IReadOnlyCollection<PlannerFood> foods, MealType meal, IReadOnlyCollection<IFoodPortion> restOfDay, PlanGoals goals, ICollection<int> without, int count, int seed)
        {
            var usable = Usable(foods, goals).Where(f => !without.Contains(f.Id)).ToList();
            var random = new Random(seed);
            var found = new Dictionary<string, KeyValuePair<double, IReadOnlyList<PlannedFood>>>();
            for (var attempt = 0; attempt < Tries; attempt++)
            {
                var chosen = Pick(usable, meal, random);
                var key = string.Join(",", chosen.Select(f => f.Id).OrderBy(id => id));
                if (chosen.Count > 0 && !found.ContainsKey(key))
                {
                    found[key] = new KeyValuePair<double, IReadOnlyList<PlannedFood>>(Fill(chosen, meal, restOfDay, goals, out var planned), planned);
                }
            }

            // First those that share no food, so the choices really differ; then the rest.
            var result = new List<IReadOnlyList<PlannedFood>>();
            var ordered = found.Values.OrderBy(f => f.Key).Select(f => f.Value).ToList();
            foreach (var option in ordered)
            {
                if (!result.SelectMany(r => r).Any(taken => option.Any(i => i.Food.Id == taken.Food.Id)))
                {
                    result.Add(option);
                }
            }

            return result.Concat(ordered.Except(result)).Take(count).ToList();
        }

        /// <summary>The amounts for foods that someone or something else chose. The same foods always give the same amounts.</summary>
        public static IReadOnlyList<PlannedFood> FillMeal(IReadOnlyList<PlannerFood> foods, MealType meal, IReadOnlyCollection<IFoodPortion> restOfDay, PlanGoals goals)
        {
            Fill(foods, meal, restOfDay, goals, out var planned);
            return planned;
        }

        /// <summary>Foods of the same kind, each in the amount with about the same calories, closest in protein first.</summary>
        public static IReadOnlyList<PlannedFood> Alternatives(PlannerFood food, IFoodPortion now, MealType meal, IReadOnlyCollection<PlannerFood> foods, ICollection<int> without, int count)
        {
            if (now.Calories == null || now.Calories == 0)
            {
                return new PlannedFood[0];
            }

            var group = GroupOf(food);
            return foods
                .Where(f => f.Id != food.Id && !without.Contains(f.Id) && f.CaloriesPer100g > 0 && (IsProtein(group) ? IsProtein(GroupOf(f)) : f.CategorySlug == food.CategorySlug))
                .Select(f => new PlannedFood(f, Clamp(f, now.Calories.Value * 100m / f.CaloriesPer100g.Value), meal))
                .OrderBy(p => Math.Abs(p.Calories.Value - now.Calories.Value) > now.Calories.Value * Tolerance)
                .ThenBy(p => p.Protein == null || now.Protein == null)
                .ThenBy(p => Math.Abs((p.Protein ?? 0) - (now.Protein ?? 0)))
                .ThenBy(p => p.Food.Name, StringComparer.OrdinalIgnoreCase)
                .Take(count)
                .ToList();
        }

        /// <summary>Foods that suit this meal, for the AI to choose from.</summary>
        public static IReadOnlyList<PlannerFood> CandidatesFor(IReadOnlyCollection<PlannerFood> foods, MealType meal, PlanGoals goals)
        {
            var groups = Parts[meal].SelectMany(p => p).Distinct().ToList();
            return Usable(foods, goals).Where(f => groups.Contains(GroupOf(f))).ToList();
        }

        /// <summary>The smallest and largest amount the planner itself gives of a food, in grams.</summary>
        public static (int Min, int Max) Limits(PlannerFood food)
        {
            var isDry = food.PreparationState == PreparationState.Raw || food.PreparationState == PreparationState.Dried;
            var isDried = food.PreparationState == PreparationState.Dried;
            var group = GroupOf(food);
            if (group == Group.Nuts)
            {
                return (10, 40);
            }

            if (food.CaloriesPer100g > 450)
            {
                return (5, 30); // oil, butter, fried snacks
            }

            switch (group)
            {
                case Group.Grain:
                    return isDry ? (30, 100) : (60, 300);
                case Group.Protein:
                    return isDry ? (25, 100) : (50, 250);
                case Group.Meat:
                    return isDried ? (10, 40) : (50, 200);
                case Group.Vegetable:
                    return isDried ? (5, 40) : (50, 250);
                case Group.Fruit:
                    return isDried ? (10, 40) : (80, 250);
                case Group.Dairy:
                    return food.CaloriesPer100g > 200 ? (20, 80) : (100, 300);
                case Group.Beverage:
                    return isDried ? (5, 10) : (100, 250);
                default:
                    return (20, 200);
            }
        }

        private static List<PlannerFood> Usable(IEnumerable<PlannerFood> foods, PlanGoals goals) => foods.Where(f => HasNeededValues(f, goals)).OrderBy(f => f.Id).ToList();

        private static Group GroupOf(PlannerFood food) => food.CategorySlug != null && Groups.TryGetValue(food.CategorySlug, out var group) ? group : Group.None;

        private static bool IsProtein(Group group) => group == Group.Protein || group == Group.Meat;

        private static List<PlannerFood> Pick(IReadOnlyCollection<PlannerFood> foods, MealType meal, Random random)
        {
            var chosen = new List<PlannerFood>();
            foreach (var part in Parts[meal])
            {
                var options = foods.Where(f => part.Contains(GroupOf(f)) && !chosen.Contains(f)).ToList();
                if (options.Count > 0)
                {
                    chosen.Add(options[random.Next(options.Count)]);
                }
            }

            return chosen;
        }

        private static double Fill(IReadOnlyList<PlannerFood> foods, MealType meal, IReadOnlyCollection<IFoodPortion> restOfDay, PlanGoals goals, out IReadOnlyList<PlannedFood> planned)
        {
            var chosen = foods.OrderBy(f => f.Id).Select(f => new PlannedFood(f, 0, meal)).ToList(); // a fixed order, because the order can change the amounts
            var score = Balance(chosen, restOfDay, goals, out var grams);
            planned = WithGrams(chosen, grams);
            return score;
        }

        private static List<PlannedFood> WithGrams(IEnumerable<PlannedFood> foods, int[] grams) => foods.Select((f, i) => new PlannedFood(f.Food, grams[i], f.Meal, f.Day)).ToList();

        /// <summary>Starts in the middle of every food's limits and changes one amount at a time for as long as that helps.</summary>
        private static double Balance(IReadOnlyList<PlannedFood> foods, IReadOnlyCollection<IFoodPortion> fixedFoods, PlanGoals goals, out int[] grams)
        {
            var limits = foods.Select(f => Limits(f.Food)).ToArray();
            var values = foods.Select(f => new[] { Per(f.Food.CaloriesPer100g), Per(f.Food.ProteinPer100g), Per(f.Food.CarbohydratePer100g), Per(f.Food.FatPer100g) }).ToArray();
            var meals = foods.Select(f => (int)f.Meal).ToArray();
            var targets = PlanNutrient.All.Select(n => (double)(n.GoalIn(goals) ?? 0)).ToArray();
            var start = PlanNutrient.All.Select(n => (double)(n.SumOf(fixedFoods).Amount ?? 0)).ToArray();
            var amounts = limits.Select(l => Round((l.Min + l.Max) / 2m)).ToArray();
            var best = Score(amounts);
            foreach (var step in new[] { 50, 20, 10, 5 })
            {
                for (var improved = true; improved;)
                {
                    improved = false;
                    for (var i = 0; i < amounts.Length; i++)
                    {
                        foreach (var change in new[] { step, -step })
                        {
                            var before = amounts[i];
                            amounts[i] = Math.Max(limits[i].Min, Math.Min(limits[i].Max, before + change));
                            var score = Score(amounts);
                            if (score < best - 1e-9)
                            {
                                best = score;
                                improved = true;
                            }
                            else
                            {
                                amounts[i] = before;
                            }
                        }
                    }
                }
            }

            grams = amounts;
            return best;

            double Score(int[] now)
            {
                var totals = (double[])start.Clone();
                var perMeal = new double[4];
                var balance = 0.0;
                for (var i = 0; i < now.Length; i++)
                {
                    for (var n = 0; n < totals.Length; n++)
                    {
                        totals[n] += values[i][n] * now[i];
                    }

                    perMeal[meals[i]] += values[i][0] * now[i];
                    var fromMiddle = (now[i] - (limits[i].Min + limits[i].Max) / 2.0) / (limits[i].Max - limits[i].Min);
                    balance += 0.02 * fromMiddle * fromMiddle;
                }

                balance += 20 * Off(totals[0], targets[0]) + 5 * Off(totals[2], targets[2]) + 5 * Off(totals[3], targets[3])
                    + (totals[1] < targets[1] ? 10 : 1) * Off(totals[1], targets[1]); // a little more protein than the goal matters less
                foreach (var meal in meals.Distinct())
                {
                    balance += 0.5 * Off(perMeal[meal], Shares[(MealType)meal] * targets[0]);
                }

                return balance;
            }
        }

        private static double Off(double value, double target) => target == 0 ? 0 : (value - target) / target * ((value - target) / target);

        /// <summary>A missing value counts as zero only while choosing; it is never shown as zero. A value with a goal is never missing here.</summary>
        private static double Per(decimal? per100Grams) => (double)(per100Grams ?? 0) / 100;

        private static decimal Clamp(PlannerFood food, decimal grams)
        {
            var (min, max) = Limits(food);
            return Math.Max(min, Math.Min(max, Round(grams)));
        }

        private static int Round(decimal grams) => (int)Math.Round(grams / 5m, MidpointRounding.AwayFromZero) * 5;
    }
}
