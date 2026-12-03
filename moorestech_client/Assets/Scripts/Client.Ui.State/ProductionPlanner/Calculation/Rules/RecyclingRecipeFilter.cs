using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生レシピ（入力がその素材を食う工程でしか賄えずループに陥るもの）を見分ける
    /// Detects recycling recipes (an input only obtainable by consuming the material, which loops)
    /// </summary>
    internal static class RecyclingRecipeFilter
    {
        private static readonly IReadOnlyDictionary<MaterialKey, ResolvedProcess> NoSelections = new Dictionary<MaterialKey, ResolvedProcess>();

        internal static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            return UnobtainableInputs(catalog, recipe, material, NoSelections).Count == 0;
        }

        internal static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected)
        {
            return UnobtainableInputs(catalog, recipe, material, selected).Count == 0;
        }

        // 再生工程の割当用。素材を食わずには得られず、作り方を遡ると素材へ戻る入力（使用済み品・失敗品）
        // For regeneration: inputs unobtainable without consuming the material whose recipes lead back to it (spent or failed items)
        internal static IReadOnlyCollection<MaterialKey> SpentInputs(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            return UnobtainableInputs(catalog, recipe, material, NoSelections).Where(input => !input.Equals(material) && LeadsBackTo(catalog, input, material)).ToArray();
        }

        // start の作り方を遡り、素材を入力に使う工程へ行き着くか（探索は Walk の 1 本）
        // Whether walking start's recipes backwards reaches a recipe consuming the material (one traversal, Walk)
        private static bool LeadsBackTo(ProductionCatalog catalog, MaterialKey start, MaterialKey material)
        {
            Walk(catalog, new[] { start }, material, NoSelections, out var reachesMaterial);
            return reachesMaterial;
        }

        // starts から作り方の入力を遡って集める。素材そのものには入らず、行き着いたかだけを返す
        // Collect materials reachable backwards through recipe inputs from starts; the material itself is not entered, only reported
        private static HashSet<MaterialKey> Walk(ProductionCatalog catalog, IEnumerable<MaterialKey> starts, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected, out bool reachesMaterial)
        {
            reachesMaterial = false;
            var found = new HashSet<MaterialKey>();
            var queue = new Queue<MaterialKey>(starts);
            while (0 < queue.Count)
            {
                var next = queue.Dequeue();
                if (next.Equals(material))
                {
                    reachesMaterial = true;
                    continue;
                }
                if (!found.Add(next)) continue;
                foreach (var producer in RecipesFor(catalog, selected, next))
                {
                    foreach (var input in producer.Inputs) queue.Enqueue(input.Material);
                }
            }
            return found;
        }

        // 確定した工程はその枝だけを辿り、まだ決まっていない素材は全候補を調べる
        // Traverse only the selected branch for decided materials, and every candidate for undecided materials
        private static IReadOnlyList<ProductionRecipe> RecipesFor(ProductionCatalog catalog, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected, MaterialKey candidate)
        {
            if (!selected.TryGetValue(candidate, out var process)) return catalog.RecipesProducing(candidate);
            return process is RecipeProcess producer ? new[] { producer.Recipe } : Array.Empty<ProductionRecipe>();
        }

        private static IReadOnlyCollection<MaterialKey> UnobtainableInputs(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected)
        {
            // 入力から遡れる素材を集め、その素材を食わずに得られるものを不動点で広げる
            // Collect materials reachable from the inputs, then grow the set obtainable without consuming the material to a fixed point
            var reachable = Walk(catalog, recipe.Inputs.Select(input => input.Material), material, selected, out var reachesMaterial);

            // 入力からこの素材へ戻る道が無ければループしようがない（未解放で止まるだけの候補も順位どおり採る）
            // With no path from the inputs back to this material it cannot loop (a candidate that only stops at locked materials keeps its rank)
            if (!reachesMaterial) return Array.Empty<MaterialKey>();
            var obtainable = new HashSet<MaterialKey>();
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var candidate in reachable)
                {
                    if (obtainable.Contains(candidate) || !IsObtainable(candidate)) continue;
                    obtainable.Add(candidate);
                    changed = true;
                }
            }
            return recipe.Inputs.Select(input => input.Material).Where(input => input.Equals(material) || !obtainable.Contains(input)).Distinct().ToArray();

            #region Internal

            bool IsObtainable(MaterialKey candidate)
            {
                // 採掘・ポンプか入力が全部得られるレシピがある。作り方の無い素材は数えない（数えると自動が別の経路を選んだときにループを見逃す）
                // Has a miner/pump or a fully fed recipe; no-way materials do not count (counting them misses loops when auto picks another route)
                var hasSource = selected.TryGetValue(candidate, out var process) ? process is SourceProcess : 0 < catalog.SourcesFor(candidate).Count;
                if (hasSource) return true;
                foreach (var producer in RecipesFor(catalog, selected, candidate))
                {
                    if (AllInputsIn(producer)) return true;
                }
                return false;
            }

            bool AllInputsIn(ProductionRecipe target)
            {
                foreach (var input in target.Inputs)
                {
                    if (input.Material.Equals(material) || !obtainable.Contains(input.Material)) return false;
                }
                return true;
            }

            #endregion
        }
    }
}
