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

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets) => Build(result, targets, out _);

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
                var demandShare = process.DemandPerMinute > 0d ? Math.Min(1d, perMinute / process.DemandPerMinute) : 0d;
                var direct = Math.Min(process.ProducedPerMinute, process.DemandPerMinute - byproducts.ReceivedPerMinute(process));
                var directShare = supplierShare ?? (process.ProducedPerMinute > 0d ? demandShare * direct / process.ProducedPerMinute : 0d);
                var byproductShare = supplierShare.HasValue ? 0d : demandShare * byproducts.UsedOutputShare(process);
                var suppliers = byproductShare > 0d ? byproducts.EdgesTo(material).ToArray() : Array.Empty<PlanEdge>();

                // 祖先の副産物だけで賄う葉は、供給元を繰り返さずここで循環を示す
                // A leaf supplied entirely by ancestors marks the loop without repeating those ancestors
                var isCycle = path.Contains(material) || (directShare <= 0d && suppliers.Length > 0 && suppliers.All(edge => path.Contains(edge.From)));
                rows.Add(new PlanTreeRow(ancestorHasNext.Count, ancestorHasNext, hasNext, material, process, perMinute, process.MachineCount * directShare, isCycle, supplierShare.HasValue));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                // 供給元の枝では、その副産物を作ったレシピの稼働分を直接たどる
                // A supplier branch follows the share of the recipe run that created its by-product
                path.Add(material);
                var inputs = directShare > 0d ? inputsByConsumer[material].ToArray() : Array.Empty<PlanEdge>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var source = processes[suppliers[i].From];
                    var sourcePerMinute = source.ProducedPerMinute * byproductShare;
                    AddRow(source.Process.Material, sourcePerMinute, byproductShare, childAncestors, i < suppliers.Length - 1 || inputs.Length > 0);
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
