using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public static class DemandSolver
    {
        private const int MaxIterations = 200;
        private const double Epsilon = 1e-9;

        internal static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table, RegenerationFlows regeneration)
            => Solve(targets, table, regeneration, Array.Empty<MaterialKey>());

        internal static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table, RegenerationFlows regeneration, IReadOnlyList<MaterialKey> previousOrder)
        {
            // 目標と再生の初期流量は割当が変わるまで固定
            // Targets and initial flows stay fixed until the regeneration assignment changes.
            var (seedDemand, seedCredit) = regeneration.SeedTotals(targets, table);
            var seedGrossApproximation = seedDemand.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
            var seedCreditApproximation = seedCredit.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
            var rate = new Dictionary<MaterialKey, double>();
            var counts = new Dictionary<MaterialKey, double>();
            // 再生で副産物を入力に足しても、共有レシピを担当する通常工程の順序を保つ
            // Keep the standard process responsible for a shared recipe when regeneration adds demand for its by-product.
            var order = new List<MaterialKey>(previousOrder);
            var discovered = new HashSet<MaterialKey>(order);
            var (gross, credit, ownRecipeCredit, ownRecipeDemand) = Accumulate(rate);
            for (var iteration = 0; iteration < MaxIterations; iteration++)
            {
                // 今の稼働量から総需要と副産物を数え、正味の需要で次の稼働量を出す
                // Count gross demand and by-products from the current rates, then derive the next rates from net demand
                foreach (var material in gross.Keys) if (discovered.Add(material)) order.Add(material);
                var (next, nextCounts) = NextRates(gross, credit, ownRecipeCredit, ownRecipeDemand);
                var totals = Accumulate(next);
                if (!Finite(next) || !Finite(totals.Item1) || !Finite(totals.Item2) || !Finite(totals.Item3) || !Finite(totals.Item4) || !DemandEquipment.CanDisplay(table, next, nextCounts, totals.Item2))
                {
                    if (TryBalance(out var balanced)) return balanced;
                    Debug.LogWarning("[DemandSolver] demand exceeded finite precision; showing the last finite iteration");
                    return new DemandSolution(DemandSolveStatus.NotConverged, rate, counts, gross, credit, Present(gross, credit));
                }
                // 台数の整数境界では近似停止せず、収支式から実際の稼働量を決める
                // Resolve a changing near-fixed point from material balance before rounding equipment.
                var converged = rate.Count == next.Count && next.All(pair => rate.TryGetValue(pair.Key, out var old) && old == pair.Value);
                if (!converged && IsSame(rate, next) && TryBalance(out var precise)) return precise;
                rate = next;
                counts = nextCounts;
                (gross, credit, ownRecipeCredit, ownRecipeDemand) = totals;
                if (!converged) continue;
                if (TryBalance(out var verified)) return verified;
                Debug.LogWarning("[DemandSolver] the unchanged iteration does not satisfy the original material balance");
                return new DemandSolution(DemandSolveStatus.NotConverged, rate, counts, gross, credit, Present(gross, credit));
            }

            if (TryBalance(out var simultaneous)) return simultaneous;
            Debug.LogWarning($"[DemandSolver] demand did not converge in {MaxIterations} iterations (a recipe cycle needs more than it returns)");
            return new DemandSolution(DemandSolveStatus.NotConverged, rate, counts, gross, credit, Present(gross, credit));

            #region Internal

            (Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>) Accumulate(Dictionary<MaterialKey, double> current)
            {
                // ownRecipeCredit は「その素材自身と同じレシピ」から来た副産物（自分の稼働で賄う分なので需要から引かない）
                // ownRecipeCredit is by-product from the material's own recipe (covered by its own run, so not subtracted from demand)
                var gross = new Dictionary<MaterialKey, double>(seedGrossApproximation);
                var credit = new Dictionary<MaterialKey, double>(seedCreditApproximation);
                var ownRecipeCredit = new Dictionary<MaterialKey, double>();
                var ownRecipeDemand = new Dictionary<MaterialKey, double>();
                foreach (var (material, runRate) in current)
                {
                    // レシピだけが入力を要求し副産物を出す（取り方・供給・未解放はそこで止まる）
                    // Only recipes demand inputs and yield by-products (sources, supply and locked stop there)
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var modifiers = table.ModifiersOf(material);
                    foreach (var input in recipe.Recipe.Inputs)
                    {
                        var amount = ProcessMachineMath.MultiplyFlow(runRate, input.Amount);
                        Add(gross, input.Material, amount);
                        if (UsesSameRecipe(input.Material, recipe)) Add(ownRecipeDemand, input.Material, amount);
                    }
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (output.Material.Equals(material)) continue;
                        var amount = ProcessMachineMath.OutputPerMinute(output, modifiers, runRate);
                        Add(credit, output.Material, amount);
                        if (UsesSameRecipe(output.Material, recipe)) Add(ownRecipeCredit, output.Material, amount);
                    }
                }
                return (gross, credit, ownRecipeCredit, ownRecipeDemand);
            }

            bool TryBalance(out DemandSolution solution)
            {
                solution = null;
                if (!CyclicRecipeBalance.TrySolve(seedDemand, seedCredit, order, table, out var exactRates, out var recipeCounts)) return false;
                var (flowRates, flowDemand, byproducts, exactCredit) = DemandEquipment.BalanceFlows(seedDemand, seedCredit, table, exactRates);
                var balanced = flowRates.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
                var demand = flowDemand.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
                if (!Finite(demand) || !Finite(byproducts) || !Finite(balanced)) return false;
                var balancedCounts = DemandEquipment.CountsForBalance(table, flowRates, recipeCounts);
                if (!DemandEquipment.CanDisplay(table, balanced, balancedCounts, byproducts)) return false;
                rate = balanced;
                solution = new DemandSolution(DemandSolveStatus.Converged, balanced, balancedCounts, demand, byproducts, Present(demand, byproducts), flowRates, flowDemand, exactCredit);
                return true;
            }

            static bool Finite(Dictionary<MaterialKey, double> values) => values.Values.All(value => !double.IsNaN(value) && !double.IsInfinity(value));

            bool UsesSameRecipe(MaterialKey material, RecipeProcess recipe) => table.Get(material) is RecipeProcess other && other.Recipe == recipe.Recipe;

            (Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>) NextRates(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit, Dictionary<MaterialKey, double> ownRecipeCredit, Dictionary<MaterialKey, double> ownRecipeDemand)
            {
                // 同じレシピの素材は、先に見つかった素材（持ち主）の稼働量にまとめ、各素材の必要回数の最大を採る
                // Materials of one recipe share the run rate of the first-found one (the owner), taking the largest required crafts
                var next = new Dictionary<MaterialKey, double>();
                var equipment = new Dictionary<MaterialKey, double>();
                var runsByRecipe = new Dictionary<ProductionRecipe, double>();
                var ownerByRecipe = new Dictionary<ProductionRecipe, MaterialKey>();
                foreach (var material in order)
                {
                    if (!gross.TryGetValue(material, out var demand)) continue;
                    var process = table.Get(material);
                    if (process is not RecipeProcess recipe)
                    {
                        var rest = demand - Value(credit, material);
                        if (0d < rest)
                        {
                            next[material] = rest;
                            equipment[material] = ProcessMachineMath.MachineCount(process, rest, ProcessModifiers.None);
                        }
                        continue;
                    }
                    var guid = recipe.Recipe;
                    if (!ownerByRecipe.TryGetValue(guid, out var owner)) ownerByRecipe[guid] = owner = material;
                    // 同じレシピの中で戻す量は純増の式で差し引くため、外からの需要だけで稼働量を決める
                    // The rate formula deducts internal recycling, so base the run rate on external demand
                    var need = DemandEquipment.NetDemand(material, demand, credit, ownRecipeCredit, ownRecipeDemand);
                    if (need <= 0d) continue;
                    var modifiers = table.ModifiersOf(owner);
                    var runs = ProcessMachineMath.RunRateFor(process, need, modifiers);
                    equipment[owner] = Math.Max(Value(equipment, owner), ProcessMachineMath.CountForDemand(recipe, need, modifiers));
                    runsByRecipe[guid] = Math.Max(Value(runsByRecipe, guid), runs);
                }
                foreach (var (guid, runs) in runsByRecipe) next[ownerByRecipe[guid]] = runs;
                return (next, equipment);
            }

            bool IsSame(Dictionary<MaterialKey, double> a, Dictionary<MaterialKey, double> b)
            {
                if (a.Count != b.Count) return false;
                foreach (var (material, value) in b)
                {
                    if (!a.TryGetValue(material, out var previous) || Epsilon * Math.Max(Math.Abs(previous), Math.Abs(value)) < Math.Abs(previous - value)) return false;
                }
                return true;
            }

            List<MaterialKey> Present(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit)
            {
                // 目標を先頭に、需要が見つかった順（目標から近い順）、最後に誰も使わない副産物（余剰の箱）
                // Targets first, then discovery order (closest first), then unused by-products (surplus boxes)
                return targets.Select(target => MaterialKey.Item(target.ItemGuid))
                    .Concat(order.Where(material => gross.ContainsKey(material) || credit.ContainsKey(material) || rate.ContainsKey(material)))
                    .Concat(gross.Keys).Concat(credit.Keys).Concat(regeneration.OutputMaterials).Distinct().ToList();
            }

            void Add(Dictionary<MaterialKey, double> map, MaterialKey material, double amount)
            {
                map[material] = Value(map, material) + amount;
            }

            #endregion
        }

        private static double Value<TKey>(Dictionary<TKey, double> map, TKey key) => map.TryGetValue(key, out var value) ? value : 0d;
    }
}
