using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal sealed class AutoProcessSelection
    {
        private readonly Dictionary<MaterialKey, ResolvedProcess> _selected = new();

        public AutoProcessSelection(ProductionCatalog catalog)
        {
            // 目標や参照順に依らず、先に決めた素材の採取候補を後の循環判定で当てにしない
            // Use a target-independent order, so later choices cannot count unused source alternatives of fixed materials
            foreach (var material in catalog.RecipeMaterials.OrderBy(m => m.Guid).ThenBy(m => m.Kind))
            {
                var candidates = ProcessResolver.ListCandidates(catalog, material);
                var chosen = candidates.FirstOrDefault(candidate => candidate is not RecipeProcess recipe
                    || (RecyclingRecipeFilter.FeedsWithoutConsuming(catalog, recipe.Recipe, material)
                        && RecyclingRecipeFilter.FeedsWithoutConsuming(catalog, recipe.Recipe, material, _selected)));

                // 全候補が循環なら使用時に通知・記録
                // Report all-cyclic candidates in the result and log when used.
                _selected.Add(material, chosen ?? new RecipeProcess(material, ((RecipeProcess)candidates[0]).Recipe, true));
            }
        }

        public bool TryGet(MaterialKey material, out ResolvedProcess process)
        {
            if (!_selected.TryGetValue(material, out process)) return false;
            if (process is RecipeProcess { IsAutoCycleFallback: true })
            {
                Debug.LogWarning($"[ProcessResolver] every candidate for {material} loops back through a process that consumes it; auto keeps the top candidate");
            }
            return true;
        }
    }
}
