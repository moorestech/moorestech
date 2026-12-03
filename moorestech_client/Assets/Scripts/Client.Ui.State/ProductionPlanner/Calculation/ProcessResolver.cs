using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
        private static readonly ConditionalWeakTable<ProductionCatalog, AutoProcessSelection> AutoSelections = new();

        public static ResolvedProcess Resolve(ProductionCatalog catalog, PlanStandardProcessSetting setting)
        {
            // 「ここで止める」は機械の選択より優先する
            // "Stop here" takes precedence over the machine choice
            var material = setting.Material;
            if (setting.Endpoint == ProcessEndpoint.Supply) return new SuppliedProcess(material);

            switch (setting.Machine)
            {
                case ManualRecipeChoice manual:
                    var recipes = catalog.RecipesProducing(material);
                    var recipe = recipes.FirstOrDefault(candidate => candidate.RecipeGuid == manual.RecipeGuid)
                        ?? recipes.FirstOrDefault(candidate => candidate.BaseRecipeGuid == manual.RecipeGuid); // silent-ok: 旧セーブのマスタIDは対象素材で従来解決したレベルに対応 / 復元した工程に表示する
                    if (recipe != null) return new RecipeProcess(material, recipe);
                    return Unavailable($"manual recipe {manual.RecipeGuid}");
                case ManualSourceChoice manual:
                    if (catalog.TryGetSource(manual.BlockGuid, material, out var source)) return new SourceProcess(source);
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
            // 計算と候補表示は、カタログだけで決まる同じ自動選定を使う
            // Calculation and candidate labels share the same catalog-wide auto selection
            var selection = AutoSelections.GetValue(catalog, static key => new AutoProcessSelection(key));
            if (selection.TryGet(material, out var process)) return process;
            return ListCandidates(catalog, material).FirstOrDefault() ?? new LockedProcess(material);
        }

        public static IReadOnlyList<ResolvedProcess> ListCandidates(ProductionCatalog catalog, MaterialKey material)
        {
            // 機械の sortPriority が大きい順 → 1 台あたり毎分出力の多い順 → Guid 順
            // Larger machine sortPriority first, then higher per-machine output, then Guid order
            var candidates = new List<(ResolvedProcess process, int priority, double perMinute, string key)>();
            foreach (var recipe in catalog.RecipesProducing(material)) candidates.Add((new RecipeProcess(material, recipe), recipe.Machine.SortPriority, recipe.PerMinutePerMachine(material), recipe.BaseRecipeGuid.ToString()));
            foreach (var source in catalog.SourcesFor(material)) candidates.Add((new SourceProcess(source), source.Machine.SortPriority, source.PerMinutePerMachine, source.Machine.BlockGuid.ToString()));
            return candidates
                .OrderByDescending(c => c.priority)
                .ThenByDescending(c => c.perMinute)
                .ThenBy(c => c.key, StringComparer.Ordinal)
                .Select(c => c.process)
                .ToList();
        }
    }
}
