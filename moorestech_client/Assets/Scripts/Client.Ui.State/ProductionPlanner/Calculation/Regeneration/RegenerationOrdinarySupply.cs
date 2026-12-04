using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    // 他の出力のために稼働する分だけを再生に使える通常の併産として数える
    // Count only production required by other outputs as ordinary co-production available for regeneration.
    internal sealed class RegenerationOrdinarySupply
    {
        private readonly Dictionary<MaterialKey, MaterialRunRatio> _credit;
        private readonly Dictionary<MaterialKey, List<(ProductionRecipe Recipe, bool IsCoproduct)>> _producers = new();

        internal RegenerationOrdinarySupply(DemandSolution solution, ProcessTable table)
        {
            _credit = solution.ExactCredit.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var (owner, rate) in solution.ExactRates)
            {
                if (rate.Sign <= 0 || table.Get(owner) is not RecipeProcess process) continue;
                var recipe = process.Recipe;
                var modifiers = table.ModifiersOf(owner);
                var outputs = recipe.Outputs.Select(output => output.Material).Distinct().Where(output => 0d < recipe.OutputPerCraft(output)).ToArray();
                foreach (var output in outputs)
                {
                    if (!_producers.TryGetValue(output, out var producers)) _producers.Add(output, producers = new List<(ProductionRecipe, bool)>());
                    // 他の製法が担当する出力は通常ソルバーで全量が副産物になる
                    // Outputs assigned to other recipes are already credited in full by the ordinary solver.
                    if (table.Get(output) is not RecipeProcess selected || selected.Recipe != recipe)
                    {
                        producers.Add((recipe, true));
                        continue;
                    }
                    var required = default(MaterialRunRatio);
                    foreach (var other in outputs)
                    {
                        if (other.Equals(output) || table.Get(other) is not RecipeProcess shared || shared.Recipe != recipe) continue;
                        var units = RegenerationRun.OutputPerRun(process, modifiers, other);
                        var used = RegenerationRun.InputPerRun(process, other);
                        if ((units - used).Sign <= 0) continue;
                        solution.ExactDemand.TryGetValue(other, out var demand);
                        solution.ExactCredit.TryGetValue(other, out var credit);
                        if (!other.Equals(owner)) credit -= rate * units;
                        var runs = (demand - credit - rate * used) / (units - used);
                        if (0 < runs.CompareTo(required)) required = runs;
                    }
                    producers.Add((recipe, 0 < required.Sign));
                    var coefficient = RegenerationRun.OutputPerRun(process, modifiers, output);
                    var existing = output.Equals(owner) ? default : rate;
                    _credit[output] = CreditOf(output) + ((0 < required.CompareTo(rate) ? rate : required) - existing) * coefficient;
                }
            }
        }

        internal MaterialRunRatio CreditOf(MaterialKey material) => _credit.TryGetValue(material, out var credit) ? credit : default;

        internal bool IsCoproductFromConsuming(MaterialKey input, MaterialKey returned)
        {
            var pending = new Queue<MaterialKey>();
            var visited = new HashSet<MaterialKey>();
            pending.Enqueue(input);
            while (0 < pending.Count)
            {
                var material = pending.Dequeue();
                if (!visited.Add(material) || !_producers.TryGetValue(material, out var producers)) continue;
                // 最初に辿るのは通常工程の併産だけ。その先では原料を作る主工程も辿る
                // Start from actual co-production, then follow the active upstream suppliers of its ingredients.
                foreach (var (source, isCoproduct) in producers)
                {
                    if (material.Equals(input) && !isCoproduct) continue;
                    foreach (var ingredient in source.Inputs)
                    {
                        if (ingredient.Material.Equals(returned)) return true;
                        pending.Enqueue(ingredient.Material);
                    }
                }
            }
            return false;
        }
    }
}
