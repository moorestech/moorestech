using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程の設定と生産カタログから、その素材の作り方を決める
    /// Decides how a material is obtained from its process setting and the production catalog
    /// </summary>
    public static class ProcessResolver
    {
        public static ResolvedProcess Resolve(ProductionCatalog catalog, PlanProcessSetting setting)
        {
            // 「ここで止める」は機械の選択より優先する
            // "Stop here" takes precedence over the machine choice
            var material = setting.Material;
            if (setting.Endpoint == ProcessEndpoint.Supply) return new SuppliedProcess(material);

            switch (setting.Machine)
            {
                case ManualRecipeChoice manual:
                    var recipe = catalog.RecipesProducing(material).FirstOrDefault(candidate => candidate.RecipeGuid == manual.RecipeGuid);
                    if (recipe != null) return new RecipeProcess(material, false, recipe);
                    return Unavailable($"manual recipe {manual.RecipeGuid}");
                case ManualSourceChoice manual:
                    if (catalog.TryGetSource(manual.BlockGuid, material, out var source)) return new SourceProcess(material, false, source);
                    return Unavailable($"manual source block {manual.BlockGuid}");
                default:
                    return ResolveAuto(catalog, material);
            }

            #region Internal

            ResolvedProcess Unavailable(string what)
            {
                // 手動で選んだものが今のカタログに無い。黙って自動へ替えず未解放として見せる
                // A manual pick is missing from the current catalog; show it as locked instead of silently switching to auto
                Debug.LogWarning($"[ProcessResolver] {what} for {material} is not available under the current unlock state; shown as locked");
                return new LockedProcess(material);
            }

            #endregion
        }

        public static ResolvedProcess ResolveAuto(ProductionCatalog catalog, MaterialKey material)
        {
            // 順位どおりに見て、採ると循環する（入力がこの素材を食う工程でしか賄えない）レシピは飛ばす。手動なら選べる
            // Walk in rank order and skip recipes that would loop (an input only obtainable by consuming this material); manual picks still allow them
            var candidates = ListCandidates(catalog, material);
            if (candidates.Count == 0) return new LockedProcess(material);
            foreach (var candidate in candidates)
            {
                if (candidate is not RecipeProcess recipe || RecyclingRecipeFilter.FeedsWithoutConsuming(catalog, recipe.Recipe, material)) return candidate;
            }

            // 全候補が循環する。先頭を採って計算を続け、需要が回り続ければ画面の「未収束」の帯で見え、ここでもログに残す
            // Every candidate loops: keep the top one, so a runaway demand shows the "not converged" banner, and log it here too
            Debug.LogWarning($"[ProcessResolver] every candidate for {material} loops back through a process that consumes it; auto keeps the top candidate");
            return candidates[0];
        }

        public static IReadOnlyList<ResolvedProcess> ListCandidates(ProductionCatalog catalog, MaterialKey material)
        {
            // 機械の sortPriority が大きい順 → 1 台あたり毎分出力の多い順 → Guid 順
            // Larger machine sortPriority first, then higher per-machine output, then Guid order
            var candidates = new List<(ResolvedProcess process, int priority, double perMinute, string key)>();
            foreach (var recipe in catalog.RecipesProducing(material)) candidates.Add((new RecipeProcess(material, true, recipe), recipe.Machine.SortPriority, recipe.PerMinutePerMachine(material), recipe.RecipeGuid.ToString()));
            foreach (var source in catalog.SourcesFor(material)) candidates.Add((new SourceProcess(material, true, source), source.Machine.SortPriority, source.PerMinutePerMachine, source.Machine.BlockGuid.ToString()));
            return candidates
                .OrderByDescending(c => c.priority)
                .ThenByDescending(c => c.perMinute)
                .ThenBy(c => c.key, StringComparer.Ordinal)
                .Select(c => c.process)
                .ToList();
        }
    }
}
