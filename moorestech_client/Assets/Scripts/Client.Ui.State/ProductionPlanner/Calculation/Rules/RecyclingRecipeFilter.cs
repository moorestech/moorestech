using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 自動選定で再生レシピ（入力がその素材を食う工程でしか賄えずループに陥るもの）を見分ける
    /// Detects recycling recipes for auto selection (an input only obtainable by consuming the material, which loops)
    /// </summary>
    public static class RecyclingRecipeFilter
    {
        public static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            // 入力から遡れる素材を集め、その素材を食わずに得られるものを不動点で広げる
            // Collect materials reachable from the inputs, then grow the set obtainable without consuming the material to a fixed point
            var reachesMaterial = false;
            var reachable = CollectReachable();

            // 入力からこの素材へ戻る道が無ければループしようがない（未解放で止まるだけの候補も順位どおり採る）
            // With no path from the inputs back to this material it cannot loop (a candidate that only stops at locked materials keeps its rank)
            if (!reachesMaterial) return true;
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
            return AllInputsIn(recipe);

            #region Internal

            HashSet<MaterialKey> CollectReachable()
            {
                var found = new HashSet<MaterialKey>();
                var queue = new Queue<MaterialKey>();
                foreach (var input in recipe.Inputs) queue.Enqueue(input.Material);
                while (0 < queue.Count)
                {
                    var next = queue.Dequeue();
                    if (next.Equals(material))
                    {
                        reachesMaterial = true;
                        continue;
                    }
                    if (!found.Add(next)) continue;
                    foreach (var producer in catalog.RecipesProducing(next))
                    {
                        foreach (var input in producer.Inputs) queue.Enqueue(input.Material);
                    }
                }
                return found;
            }

            bool IsObtainable(MaterialKey candidate)
            {
                // 採掘・ポンプか入力が全部得られるレシピがある。作り方の無い素材は数えない（数えると自動が別の経路を選んだときにループを見逃す）
                // Has a miner/pump or a fully fed recipe; no-way materials do not count (counting them misses loops when auto picks another route)
                if (0 < catalog.SourcesFor(candidate).Count) return true;
                foreach (var producer in catalog.RecipesProducing(candidate))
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
