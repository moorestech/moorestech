using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 原料を左、目標を右に配置／同じ列は上から並べる
    /// Place raw materials on the left and targets on the right / Stack each column from the top
    /// </summary>
    public static class PlanGraphAutoLayout
    {
        public const float ColumnWidth = 280f;
        // 副産物の行と折り返した循環の説明まで含むカードの高さを確保する
        // Leave room for cards that show both a by-product rate and a wrapped cycle warning.
        private const float RowHeight = 280f;

        internal static IReadOnlyDictionary<ProcessKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanNodePosition> saved)
        {
            // 依存グラフの強連結成分を同じ列に畳み、循環を跨ぐ辺だけで深さを求める
            // Collapse strongly connected components to a single column before applying inter-component constraints.
            var keys = result.Processes.Select(p => p.Key).ToList();
            var upstream = keys.ToDictionary(k => k, _ => new List<ProcessKey>());
            var downstream = keys.ToDictionary(k => k, _ => new List<ProcessKey>());
            foreach (var edge in result.Edges)
            {
                if (!upstream.ContainsKey(edge.FromProcess) || !upstream.ContainsKey(edge.ToProcess))
                    throw new InvalidOperationException($"Missing production process on edge {edge.FromProcess} → {edge.ToProcess}");
                var (left, right) = FlowsRight(edge) ? (edge.FromProcess, edge.ToProcess) : (edge.ToProcess, edge.FromProcess);
                upstream[right].Add(left);
                downstream[left].Add(right);
            }
            var visited = new HashSet<ProcessKey>();
            var finish = new List<ProcessKey>();
            foreach (var key in keys) Visit(key);
            var component = new Dictionary<ProcessKey, int>();
            var count = 0;
            for (var i = finish.Count - 1; 0 <= i; i--)
                if (!component.ContainsKey(finish[i])) Assign(finish[i], count++);

            var depth = new int[count];
            var targetGroups = new HashSet<int>(targets.Select(t => component[ProcessKey.Standard(MaterialKey.Item(t.ItemGuid))]));
            for (var pass = 0; pass < count; pass++)
            {
                var changed = false;
                foreach (var edge in result.Edges)
                {
                    var input = FlowsRight(edge);
                    var (left, right) = input ? (component[edge.FromProcess], component[edge.ToProcess]) : (component[edge.ToProcess], component[edge.FromProcess]);
                    var wanted = depth[right] + (input ? 1 : -1);
                    if (left == right || targetGroups.Contains(left) || wanted <= depth[left]) continue;
                    depth[left] = wanted;
                    changed = true;
                }
                if (!changed) break;
            }

            // 保存位置は通常・再生のどちらの工程にもそのまま当てる。残りは列ごとに見つかった順で上から置く（Y 上向きなので下へ行くほど負）
            // Saved positions apply to standard and regeneration processes alike; the rest go top-down per column in discovery order (Y up, so lower rows are negative)
            var positions = saved.Where(node => component.ContainsKey(node.Process)).ToDictionary(node => node.Process, node => node.Position);
            var reserved = positions.Values.ToArray();
            foreach (var column in keys.GroupBy(k => depth[component[k]]))
            {
                var row = 0;
                foreach (var key in column)
                {
                    if (positions.ContainsKey(key)) continue;
                    Vector2 candidate;
                    do candidate = new Vector2(-column.Key * ColumnWidth, -row++ * RowHeight);
                    while (reserved.Any(point => Mathf.Abs(point.x - candidate.x) < ColumnWidth && Mathf.Abs(point.y - candidate.y) < RowHeight));
                    positions.Add(key, candidate);
                }
            }
            return positions;

            #region Internal

            // 入力と再生は出どころが左、副産物は作る側が左
            // Inputs and regeneration put the source on the left; by-products put the producer on the left
            static bool FlowsRight(PlanEdge edge) => edge.Kind != PlanEdgeKind.Byproduct;

            void Visit(ProcessKey key)
            {
                if (!visited.Add(key)) return;
                foreach (var next in upstream[key]) Visit(next);
                finish.Add(key);
            }

            void Assign(ProcessKey key, int id)
            {
                if (!component.TryAdd(key, id)) return;
                foreach (var next in downstream[key]) Assign(next, id);
            }

            #endregion
        }
    }
}
