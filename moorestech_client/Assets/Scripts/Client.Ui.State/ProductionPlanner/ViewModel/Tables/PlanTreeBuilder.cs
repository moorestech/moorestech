using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 目標から原料までの L 字ツリーの行（同じ素材も使い先ごとに別の行）
    /// Rows of the L-shaped tree from targets to raw materials (one row per consumer even for the same material)
    /// </summary>
    public static class PlanTreeBuilder
    {
        public const int MaxRows = 400;

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, out bool truncated)
        {
            var rows = new List<PlanTreeRow>();
            var path = new HashSet<MaterialKey>();
            var processes = result.Processes.ToDictionary(p => p.Process.Material);
            var inputsByConsumer = result.Edges.Where(e => e.Kind == PlanEdgeKind.Input).ToLookup(e => e.To);
            var byproducts = new ProductionByproductFlow(result);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(MaterialKey.Item(targets[i].ItemGuid), targets[i].PerMinute, null, Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(MaterialKey material, double perMinute, double? supplierShare, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、画面で打ち切りを知らせる
                // Report truncation to the view only if there is a row past the limit
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                // 需要の枝には副産物を優先配分し、残りだけを直接生産とする
                // Demand branches consume by-products first, then use direct production for the balance
                var process = processes[material];
                var recycled = inputsByConsumer[material].Where(edge => edge.From.Equals(material)).Sum(edge => edge.PerMinute);
                var externalDemand = Math.Max(0d, process.DemandPerMinute - recycled);
                var netOutput = Math.Max(0d, process.ProducedPerMinute - recycled);
                var available = byproducts.EdgesTo(material).Sum(edge => edge.PerMinute);
                var direct = Math.Min(netOutput, Math.Max(0d, externalDemand - available));
                var branchDemand = Math.Min(perMinute, externalDemand);
                var branchDirect = supplierShare.HasValue ? netOutput * supplierShare.Value
                    : direct == externalDemand ? branchDemand : 0d < externalDemand ? branchDemand * (direct / externalDemand) : 0d;
                var directShare = supplierShare ?? (0d < netOutput ? branchDirect / netOutput : 0d);
                var byproductShare = supplierShare.HasValue || available <= 0d || externalDemand <= 0d ? 0d
                    : Math.Min(1d, externalDemand / available) * (branchDemand / externalDemand);
                var suppliers = 0d < byproductShare ? byproducts.EdgesTo(material).Select(edge => edge.From).Distinct().ToArray() : Array.Empty<MaterialKey>();

                // 祖先の副産物だけで賄う葉は、供給元を繰り返さずここで循環を示す
                // A leaf supplied entirely by ancestors marks the loop without repeating those ancestors
                var hasDirectShare = 0d < directShare;
                var isCycle = path.Contains(material) || (!hasDirectShare && 0 < suppliers.Length && suppliers.All(path.Contains));
                // 枝に割り当てた正味量と装着後の定格で整数境界を判定する
                // Compare branch demand directly with the installed capacity at whole-machine boundaries.
                var count = !hasDirectShare ? 0d : branchDirect == netOutput ? process.MachineCount
                    : process.Process is RecipeProcess recipe ? ProcessMachineMath.CountForDemand(recipe, branchDirect, process.Modifiers)
                    : ProcessMachineMath.MachineCount(process.Process, branchDirect, process.Modifiers);
                rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, perMinute, count, isCycle, supplierShare.HasValue));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                // 供給元の枝では、その副産物を作ったレシピの稼働分を直接たどる
                // A supplier branch follows the share of the recipe run that created its by-product
                path.Add(material);
                var inputs = hasDirectShare ? inputsByConsumer[material].ToArray() : Array.Empty<PlanEdge>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var source = processes[suppliers[i]];
                    var sourcePerMinute = source.ProducedPerMinute * byproductShare;
                    AddRow(source.Process.Material, sourcePerMinute, byproductShare, childAncestors, i < suppliers.Length - 1 || 0 < inputs.Length);
                }
                for (var i = 0; i < inputs.Length && !atLimit; i++)
                {
                    AddRow(inputs[i].From, inputs[i].PerMinute * directShare, null, childAncestors, i < inputs.Length - 1);
                }
                path.Remove(material);
            }

            #endregion
        }
    }
}
