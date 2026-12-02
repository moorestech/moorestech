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
        internal static bool TrySolve(IReadOnlyList<PlanTarget> targets, IReadOnlyList<MaterialKey> order, ProcessTable table, out Dictionary<MaterialKey, double> rates, out Dictionary<MaterialKey, double> recipeCounts)
        {
            rates = new Dictionary<MaterialKey, double>();
            var componentCounts = new Dictionary<MaterialKey, double>();
            recipeCounts = componentCounts;
            var demands = targets.GroupBy(target => MaterialKey.Item(target.ItemGuid)).ToDictionary(group => group.Key, group => group.Sum(target => target.PerMinute));
            var materials = CollectDemands();
            var groups = materials.Where(material => table.Get(material) is RecipeProcess)
                .GroupBy(material => ((RecipeProcess)table.Get(material)).Recipe)
                .Select(group => new RecipeDemand(group.Key, group.ToArray(), table.ModifiersOf(group.First()))).ToArray();
            var influences = groups.Select(group => groups.Select(other => group != other && other.Materials.Any(material => group.NetOutput(material) != 0d)).ToArray()).ToArray();
            var components = RecipeDependencyGroups.Order(influences);

            // 反復上限より長い非循環ラインも、下流から全成分を解く
            // Solve every component downstream-first, including chains longer than the iteration limit.
            var runs = new double[groups.Length];
            foreach (var component in components)
            {
                if (!SolveComponent(component, runs)) return false;
            }
            for (var index = 0; index < groups.Length; index++)
            {
                if (runs[index] > 0d) rates.Add(groups[index].Materials[0], runs[index]);
            }
            return true;

            #region Internal

            IEnumerable<MaterialKey> CollectDemands()
            {
                // 反復中に0になった工程も変数に残し、共有レシピの持ち主は既存の発見順で決める
                // Keep zeroed recipes as variables and preserve the discovered order for equipment ownership.
                var found = new HashSet<MaterialKey>(demands.Keys);
                var pending = new List<MaterialKey>(demands.Keys);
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

            bool SolveComponent(int[] component, double[] amounts)
            {
                var rows = component.SelectMany(index => groups[index].Materials).ToArray();
                var columns = component.Select(index => groups[index]).ToArray();
                var required = rows.Select(material => Missing(material, amounts)).ToArray();
                if (component.Length == 1)
                {
                    // 単方向群は従来と同じ、必要加工回数の最大で決める
                    // For an acyclic group, retain the maximum required craft rate across its materials.
                    amounts[component[0]] = rows.Select((material, row) => ProcessMachineMath.DivideFlow(Math.Max(0d, required[row]), columns[0].NetOutput(material))).Max();
                    var owner = columns[0].Materials[0];
                    var modifiers = table.ModifiersOf(owner);
                    componentCounts[owner] = rows.Select((material, row) =>
                        ProcessMachineMath.CountForDemand((RecipeProcess)table.Get(material), Math.Max(0d, required[row]), modifiers)).Max();
                    return double.IsFinite(amounts[component[0]]);
                }

                var net = rows.Select(material => columns.Select(group => group.NetOutput(material)).ToArray()).ToArray();
                if (!NonnegativeMaterialBalance.TrySolve(net, required, out var local)) return false;
                for (var column = 0; column < component.Length; column++)
                {
                    var owner = columns[column].Materials[0];
                    var ticks = ((RecipeProcess)table.Get(owner)).Recipe.CycleTicks(table.ModifiersOf(owner).TimeMultiplier);
                    amounts[component[column]] = local[column].Runs;
                    componentCounts[owner] = local[column].MachineCount(ticks);
                }
                return true;
            }

            double Missing(MaterialKey material, double[] amounts)
            {
                var need = demands.TryGetValue(material, out var perMinute) ? perMinute : 0d;
                for (var index = 0; index < groups.Length; index++)
                {
                    need -= amounts[index] * groups[index].NetOutput(material);
                }
                return need;
            }

            #endregion
        }

        private sealed class RecipeDemand
        {
            private readonly ProductionRecipe _recipe;
            private readonly ProcessModifiers _modifiers;
            public MaterialKey[] Materials { get; }

            public RecipeDemand(ProductionRecipe recipe, MaterialKey[] materials, ProcessModifiers modifiers)
            {
                _recipe = recipe;
                Materials = materials;
                _modifiers = modifiers;
            }

            public double NetOutput(MaterialKey material) => _recipe.OutputPerCraft(material) * _modifiers.YieldOf(material) - _recipe.InputPerCraft(material);
        }
    }
}
