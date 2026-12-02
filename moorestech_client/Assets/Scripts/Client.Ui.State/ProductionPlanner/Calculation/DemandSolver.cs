using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 目標から各素材の毎分の稼働量を不動点反復で解く。同じレシピに解決された素材は 1 つの稼働量を共有する
    /// Solves per-minute run rates from the targets by fixed-point iteration; materials resolved to one recipe share one run rate
    /// </summary>
    public static class DemandSolver
    {
        public const int MaxIterations = 200;
        private const double Epsilon = 1e-9;

        public static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var rate = new Dictionary<MaterialKey, double>();
            var order = new List<MaterialKey>();
            for (var iteration = 0; iteration < MaxIterations; iteration++)
            {
                // 今の稼働量から総需要と副産物を数え、正味の需要で次の稼働量を出す
                // Count gross demand and by-products from the current rates, then derive the next rates from net demand
                var (gross, credit, ownRecipeCredit, ownRecipeDemand) = Accumulate(rate);
                foreach (var material in gross.Keys) if (!order.Contains(material)) order.Add(material);
                var next = NextRates(gross, credit, ownRecipeCredit, ownRecipeDemand);
                if (IsSame(rate, next)) return new DemandSolution(DemandSolveStatus.Converged, next, gross, credit, Present(gross, credit));
                rate = next;
            }

            Debug.LogWarning($"[DemandSolver] demand did not converge in {MaxIterations} iterations (a recipe cycle needs more than it returns)");
            var (lastGross, lastCredit, _, _) = Accumulate(rate);
            return new DemandSolution(DemandSolveStatus.NotConverged, rate, lastGross, lastCredit, Present(lastGross, lastCredit));

            #region Internal

            (Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>) Accumulate(Dictionary<MaterialKey, double> current)
            {
                // ownRecipeCredit は「その素材自身と同じレシピ」から来た副産物（自分の稼働で賄う分なので需要から引かない）
                // ownRecipeCredit is by-product from the material's own recipe (covered by its own run, so not subtracted from demand)
                var gross = new Dictionary<MaterialKey, double>();
                var credit = new Dictionary<MaterialKey, double>();
                var ownRecipeCredit = new Dictionary<MaterialKey, double>();
                var ownRecipeDemand = new Dictionary<MaterialKey, double>();
                foreach (var target in targets) Add(gross, MaterialKey.Item(target.ItemGuid), target.PerMinute);
                foreach (var (material, runRate) in current)
                {
                    // レシピだけが入力を要求し副産物を出す（取り方・供給・未解放はそこで止まる）
                    // Only recipes demand inputs and yield by-products (sources, supply and locked stop there)
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var modifiers = table.ModifiersOf(material);
                    foreach (var input in recipe.Recipe.Inputs)
                    {
                        var amount = input.Amount * runRate;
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

            bool UsesSameRecipe(MaterialKey material, RecipeProcess recipe) => table.Get(material) is RecipeProcess other && other.Recipe.RecipeGuid == recipe.Recipe.RecipeGuid;

            Dictionary<MaterialKey, double> NextRates(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit, Dictionary<MaterialKey, double> ownRecipeCredit, Dictionary<MaterialKey, double> ownRecipeDemand)
            {
                // 同じレシピの素材は、先に見つかった素材（持ち主）の稼働量にまとめ、各素材の必要回数の最大を採る
                // Materials of one recipe share the run rate of the first-found one (the owner), taking the largest required crafts
                var next = new Dictionary<MaterialKey, double>();
                var runsByRecipe = new Dictionary<Guid, double>();
                var ownerByRecipe = new Dictionary<Guid, MaterialKey>();
                foreach (var material in order)
                {
                    if (!gross.TryGetValue(material, out var demand)) continue;
                    var process = table.Get(material);
                    if (process is not RecipeProcess recipe)
                    {
                        var rest = demand - Value(credit, material);
                        if (Epsilon < rest) next[material] = rest;
                        continue;
                    }
                    var guid = recipe.Recipe.RecipeGuid;
                    if (!ownerByRecipe.TryGetValue(guid, out var owner)) ownerByRecipe[guid] = owner = material;
                    // 同じレシピの中で戻す量は純増の式で差し引くため、外からの需要だけで稼働量を決める
                    // The rate formula deducts internal recycling, so base the run rate on external demand
                    var need = demand - Value(ownRecipeDemand, material) - (Value(credit, material) - Value(ownRecipeCredit, material));
                    if (need <= Epsilon) continue;
                    var runs = ProcessMachineMath.RunRateFor(process, need, table.ModifiersOf(owner));
                    runsByRecipe[guid] = Math.Max(Value(runsByRecipe, guid), runs);
                }
                foreach (var (guid, runs) in runsByRecipe) next[ownerByRecipe[guid]] = runs;
                return next;
            }

            bool IsSame(Dictionary<MaterialKey, double> a, Dictionary<MaterialKey, double> b)
            {
                if (a.Count != b.Count) return false;
                foreach (var (material, value) in b)
                {
                    if (!a.TryGetValue(material, out var previous) || Epsilon * Math.Max(1d, Math.Abs(value)) < Math.Abs(previous - value)) return false;
                }
                return true;
            }

            List<MaterialKey> Present(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit)
            {
                // 目標を先頭に、需要が見つかった順（目標から近い順）、最後に誰も使わない副産物（余剰の箱）
                // Targets first, then discovery order (closest first), then unused by-products (surplus boxes)
                var materials = new List<MaterialKey>();
                foreach (var target in targets)
                {
                    var key = MaterialKey.Item(target.ItemGuid);
                    if (!materials.Contains(key)) materials.Add(key);
                }
                foreach (var material in order) if (!materials.Contains(material)) materials.Add(material);
                foreach (var material in gross.Keys) if (!materials.Contains(material)) materials.Add(material);
                foreach (var material in credit.Keys) if (!materials.Contains(material)) materials.Add(material);
                return materials;
            }

            #endregion
        }

        private static void Add(Dictionary<MaterialKey, double> map, MaterialKey material, double amount)
        {
            map[material] = Value(map, material) + amount;
        }

        private static double Value<TKey>(Dictionary<TKey, double> map, TKey key) => map.TryGetValue(key, out var value) ? value : 0d;
    }
}
