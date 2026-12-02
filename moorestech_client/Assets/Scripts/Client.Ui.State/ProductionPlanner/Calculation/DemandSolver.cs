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

        public static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var rate = new Dictionary<MaterialKey, double>();
            var order = new List<MaterialKey>();
            var discovered = new HashSet<MaterialKey>();
            var (gross, credit, ownRecipeCredit, ownRecipeDemand) = Accumulate(rate);
            for (var iteration = 0; iteration < MaxIterations; iteration++)
            {
                // 今の稼働量から総需要と副産物を数え、正味の需要で次の稼働量を出す
                // Count gross demand and by-products from the current rates, then derive the next rates from net demand
                foreach (var material in gross.Keys) if (discovered.Add(material)) order.Add(material);
                var next = NextRates(gross, credit, ownRecipeCredit, ownRecipeDemand);
                var totals = Accumulate(next);
                if (!Finite(next) || !Finite(totals.Item1) || !Finite(totals.Item2) || !Finite(totals.Item3) || !Finite(totals.Item4) || !CanDisplay(next, totals.Item2))
                {
                    if (TryBalance(out var balanced)) return balanced;
                    Debug.LogWarning("[DemandSolver] demand exceeded finite precision; showing the last finite iteration");
                    return new DemandSolution(DemandSolveStatus.NotConverged, rate, gross, credit, Present(gross, credit));
                }
                var converged = IsSame(rate, next);
                rate = next;
                (gross, credit, ownRecipeCredit, ownRecipeDemand) = totals;
                if (converged) return new DemandSolution(DemandSolveStatus.Converged, rate, gross, credit, Present(gross, credit));
            }

            if (TryBalance(out var simultaneous)) return simultaneous;
            Debug.LogWarning($"[DemandSolver] demand did not converge in {MaxIterations} iterations (a recipe cycle needs more than it returns)");
            return new DemandSolution(DemandSolveStatus.NotConverged, rate, gross, credit, Present(gross, credit));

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
                if (!CyclicRecipeBalance.TrySolve(targets, order, table, out var balanced)) return false;
                var (demand, byproducts, _, _) = Accumulate(balanced);
                if (!Finite(demand) || !Finite(byproducts)) return false;

                // 群の外にある採取・供給は実際の副産物を差し引き、加工の不足は許容誤差内で再確認する
                // Assign non-recipe supply from the actual outputs and verify every recipe material balance.
                var produced = new Dictionary<MaterialKey, double>();
                foreach (var (material, runs) in balanced)
                {
                    var recipe = (RecipeProcess)table.Get(material);
                    var yieldMultiplier = table.ModifiersOf(material).YieldOf(material);
                    produced.Add(material, ProcessMachineMath.MultiplyFlow(runs, recipe.Recipe.OutputPerCraft(material) * yieldMultiplier));
                }
                foreach (var (material, amount) in demand)
                {
                    var remainder = amount - Value(byproducts, material);
                    if (table.Get(material) is not RecipeProcess)
                    {
                        if (remainder > 0d) balanced.Add(material, remainder);
                        continue;
                    }
                    var made = Value(produced, material);
                    if (remainder - made > Epsilon * Math.Max(amount, made)) return false;
                }
                if (!Finite(balanced) || !CanDisplay(balanced, byproducts)) return false;
                rate = balanced;
                solution = new DemandSolution(DemandSolveStatus.Converged, balanced, demand, byproducts, Present(demand, byproducts));
                return true;
            }

            bool CanDisplay(Dictionary<MaterialKey, double> rates, Dictionary<MaterialKey, double> credits)
            {
                // 収支が有限でも設備・動力や主出力で桁あふれする反復は採用しない
                // Reject even finite flows if counts, drive, or primary output would overflow
                double machines = 0, watts = 0, torque = 0, gearPower = 0;
                foreach (var (material, runs) in rates)
                {
                    var process = table.Get(material);
                    if (!ProcessMachineMath.TryGetMachine(process, out var machine)) continue;
                    var modifiers = table.ModifiersOf(material);
                    var produced = process is RecipeProcess recipe ? ProcessMachineMath.MultiplyFlow(runs, recipe.Recipe.OutputPerCraft(material) * modifiers.YieldOf(material)) : runs;
                    if (double.IsInfinity(produced + Value(credits, material))) return false;
                    var count = ProcessMachineMath.Ceiling(ProcessMachineMath.MachineCount(process, runs, modifiers));
                    var drive = machine.Power.ForMachines(count, modifiers.PowerMultiplier);
                    machines += count;
                    watts += drive.ElectricWatts;
                    torque += drive.GearTorque;
                    gearPower += drive.GearTorque * drive.GearRpm;
                }
                return !(double.IsInfinity(machines) || double.IsInfinity(watts) || double.IsInfinity(torque) || double.IsInfinity(gearPower));
            }

            static bool Finite(Dictionary<MaterialKey, double> values) => values.Values.All(value => !double.IsNaN(value) && !double.IsInfinity(value));

            bool UsesSameRecipe(MaterialKey material, RecipeProcess recipe) => table.Get(material) is RecipeProcess other && other.Recipe == recipe.Recipe;

            Dictionary<MaterialKey, double> NextRates(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit, Dictionary<MaterialKey, double> ownRecipeCredit, Dictionary<MaterialKey, double> ownRecipeDemand)
            {
                // 同じレシピの素材は、先に見つかった素材（持ち主）の稼働量にまとめ、各素材の必要回数の最大を採る
                // Materials of one recipe share the run rate of the first-found one (the owner), taking the largest required crafts
                var next = new Dictionary<MaterialKey, double>();
                var runsByRecipe = new Dictionary<ProductionRecipe, double>();
                var ownerByRecipe = new Dictionary<ProductionRecipe, MaterialKey>();
                foreach (var material in order)
                {
                    if (!gross.TryGetValue(material, out var demand)) continue;
                    var process = table.Get(material);
                    if (process is not RecipeProcess recipe)
                    {
                        var rest = demand - Value(credit, material);
                        if (0d < rest) next[material] = rest;
                        continue;
                    }
                    var guid = recipe.Recipe;
                    if (!ownerByRecipe.TryGetValue(guid, out var owner)) ownerByRecipe[guid] = owner = material;
                    // 同じレシピの中で戻す量は純増の式で差し引くため、外からの需要だけで稼働量を決める
                    // The rate formula deducts internal recycling, so base the run rate on external demand
                    var need = demand - Value(ownRecipeDemand, material) - (Value(credit, material) - Value(ownRecipeCredit, material));
                    if (need <= 0d) continue;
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
                    .Concat(gross.Keys).Concat(credit.Keys).Distinct().ToList();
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
