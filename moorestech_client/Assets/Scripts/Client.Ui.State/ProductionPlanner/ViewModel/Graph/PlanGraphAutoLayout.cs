using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 工程の箱の自動配置（右端が目標、原料ほど左。列の中は上から並べる）
    /// Automatic box layout (targets on the right, raw materials further left; stacked top-down in each column)
    /// </summary>
    public static class PlanGraphAutoLayout
    {
        public const float ColumnWidth = 280f;
        public const float RowHeight = 150f;

        public static IReadOnlyDictionary<MaterialKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets)
        {
            // 深さ = 目標からの最長の段数。循環でも増え続けないよう素材数で打ち切る
            // Depth is the longest step count from the targets; capped by the material count so cycles cannot grow it forever
            var materials = result.Processes.Select(p => p.Process.Material).ToList();
            var depth = materials.ToDictionary(m => m, _ => 0);
            var targetKeys = new HashSet<MaterialKey>(targets.Select(t => MaterialKey.Item(t.ItemGuid)));
            for (var pass = 0; pass < materials.Count; pass++)
            {
                var changed = false;
                foreach (var edge in result.Edges)
                {
                    if (!depth.ContainsKey(edge.From) || !depth.ContainsKey(edge.To)) continue;
                    // 入力は使う側より 1 段左、副産物は作る側と同じ段の 1 つ右寄り（列を増やさない）
                    // Inputs sit one column left of the consumer; by-products share the producer's column (no extra column)
                    var (left, right) = edge.Kind == PlanEdgeKind.Input ? (edge.From, edge.To) : (edge.To, edge.From);
                    var wanted = edge.Kind == PlanEdgeKind.Input ? depth[right] + 1 : Math.Max(0, depth[right] - 1);
                    if (targetKeys.Contains(left) || wanted <= depth[left] || materials.Count < wanted) continue;
                    depth[left] = wanted;
                    changed = true;
                }
                if (!changed) break;
            }

            // 列ごとに見つかった順で上から置く（Y 上向きなので下へ行くほど負）
            // Place top-down within each column in discovery order (Y up, so lower rows are negative)
            var positions = new Dictionary<MaterialKey, Vector2>();
            foreach (var column in materials.GroupBy(m => depth[m]))
            {
                var row = 0;
                foreach (var material in column) positions[material] = new Vector2(-column.Key * ColumnWidth, -row++ * RowHeight);
            }
            return positions;
        }
    }
}
