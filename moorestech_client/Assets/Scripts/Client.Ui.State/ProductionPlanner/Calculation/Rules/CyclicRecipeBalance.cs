using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 反復で解けなかった需要を、互いに収支へ影響するレシピ群ごとに解く
    /// Solve stalled demand in groups of recipes that affect each other's material balance.
    /// </summary>
    internal static class CyclicRecipeBalance
    {
        internal static bool TrySolve(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> seedDemand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> seedCredit, IReadOnlyList<MaterialKey> order, ProcessTable table, out Dictionary<MaterialKey, MaterialRunRatio> rates, out Dictionary<MaterialKey, double> recipeCounts)
        {
            rates = new Dictionary<MaterialKey, MaterialRunRatio>();
            var componentCounts = new Dictionary<MaterialKey, double>();
            recipeCounts = componentCounts;
            // 充当だけの素材は探索の起点にせず、需要行の収支で差し引く
            // Seed discovery from demand and deduct credits only on the resulting balance rows.
            var materials = CollectDemands();
            var groups = materials.Where(material => table.Get(material) is RecipeProcess)
                .GroupBy(material => ((RecipeProcess)table.Get(material)).Recipe)
                .Select(group => new RecipeDemand(group.Key, group.ToArray(), table.ModifiersOf(group.First()))).ToArray();
            var influences = groups.Select(group => groups.Select(other => group != other && other.Materials.Any(material => group.NetOutput(material).Sign != 0)).ToArray()).ToArray();
            var components = RecipeDependencyGroups.Order(influences);

            // 反復上限より長い非循環ラインも、下流から全成分を解く
            // Solve every component downstream-first, including chains longer than the iteration limit.
            var runs = new MaterialRunRatio[groups.Length];
            foreach (var component in components)
            {
                if (!SolveComponent(component, runs)) return false;
            }
            for (var index = 0; index < groups.Length; index++)
            {
                if (runs[index].Sign > 0) rates.Add(groups[index].Materials[0], runs[index]);
            }
            return true;

            #region Internal

            IEnumerable<MaterialKey> CollectDemands()
            {
                // 反復中に0になった工程も変数に残し、共有レシピの持ち主は既存の発見順で決める
                // Keep zeroed recipes as variables and preserve the discovered order for equipment ownership.
                var found = new HashSet<MaterialKey>(seedDemand.Keys);
                var pending = new List<MaterialKey>(seedDemand.Keys);
                for (var index = 0; index < pending.Count; index++)
                {
                    if (table.Get(pending[index]) is not RecipeProcess recipe) continue;
                    foreach (var input in recipe.Recipe.Inputs)
                    {
                        if (found.Add(input.Material)) pending.Add(input.Material);
                    }
                }
                return order.Where(found.Contains).Concat(pending).Distinct();
            }

            bool SolveComponent(int[] component, MaterialRunRatio[] amounts)
            {
                var rows = component.SelectMany(index => groups[index].Materials).ToArray();
                var columns = component.Select(index => groups[index]).ToArray();
                var required = rows.Select(material => Missing(material, amounts)).ToArray();
                if (component.Length == 1)
                {
                    // 単方向群は従来と同じ、必要加工回数の最大で決める
                    // For an acyclic group, retain the maximum required craft rate across its materials.
                    var owner = columns[0].Materials[0];
                    var modifiers = table.ModifiersOf(owner);
                    var ticks = ((RecipeProcess)table.Get(owner)).Recipe.CycleTicks(modifiers.TimeMultiplier);
                    var maximum = default(MaterialRunRatio);
                    var count = 0d;
                    for (var row = 0; row < rows.Length; row++)
                    {
                        if (required[row].Sign <= 0) continue;
                        var unitsPerCraft = columns[0].NetOutput(rows[row]);
                        if (unitsPerCraft.Sign <= 0) return false;
                        var rate = required[row] / unitsPerCraft;
                        if (rate.CompareTo(maximum) > 0) maximum = rate;
                        count = Math.Max(count, rate.MachineCount(ticks, required[row], unitsPerCraft));
                    }
                    amounts[component[0]] = maximum;
                    componentCounts[owner] = count;
                    return double.IsFinite(maximum.Runs);
                }

                var net = rows.Select(material => columns.Select(group => group.NetOutput(material)).ToArray()).ToArray();
                if (!NonnegativeMaterialBalance.TrySolve(net, required, out var local)) return false;
                for (var column = 0; column < component.Length; column++)
                {
                    var owner = columns[column].Materials[0];
                    var ticks = ((RecipeProcess)table.Get(owner)).Recipe.CycleTicks(table.ModifiersOf(owner).TimeMultiplier);
                    amounts[component[column]] = local[column];
                    componentCounts[owner] = local[column].MachineCount(ticks);
                }
                return true;
            }

            MaterialRunRatio Missing(MaterialKey material, MaterialRunRatio[] amounts)
            {
                seedDemand.TryGetValue(material, out var perMinute);
                seedCredit.TryGetValue(material, out var credit);
                var need = perMinute - credit;
                for (var index = 0; index < groups.Length; index++)
                {
                    if (amounts[index].Sign == 0) continue;
                    var output = groups[index].NetOutput(material);
                    if (output.Sign != 0) need -= amounts[index] * output;
                }
                return need;
            }

            #endregion
        }

        private sealed class RecipeDemand
        {
            private readonly Dictionary<MaterialKey, MaterialRunRatio> _net = new();
            public MaterialKey[] Materials { get; }

            public RecipeDemand(ProductionRecipe recipe, MaterialKey[] materials, ProcessModifiers modifiers)
            {
                Materials = materials;
                foreach (var input in recipe.Inputs) _net[input.Material] = NetOutput(input.Material) - MaterialRunRatio.FromDouble(input.Amount);
                foreach (var output in recipe.Outputs) _net[output.Material] = NetOutput(output.Material)
                    + MaterialRunRatio.FromDouble(output.Amount) * MaterialRunRatio.FromDouble(modifiers.YieldOf(output.Material));
            }

            public MaterialRunRatio NetOutput(MaterialKey material) => _net.TryGetValue(material, out var value) ? value : default;
        }
    }
}
