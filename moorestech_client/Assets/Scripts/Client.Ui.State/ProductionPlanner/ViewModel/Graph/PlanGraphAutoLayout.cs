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
        private const float RowHeight = 150f;

        internal static IReadOnlyDictionary<MaterialKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanNodePosition> saved)
        {
            // 依存グラフの強連結成分を同じ列に畳み、循環を跨ぐ辺だけで深さを求める
            // Collapse strongly connected components to a single column before applying inter-component constraints.
            var materials = result.Processes.Select(p => p.Process.Material).ToList();
            var upstream = materials.ToDictionary(m => m, _ => new List<MaterialKey>());
            var downstream = materials.ToDictionary(m => m, _ => new List<MaterialKey>());
            foreach (var edge in result.Edges)
            {
                if (!upstream.ContainsKey(edge.From) || !upstream.ContainsKey(edge.To))
                    throw new InvalidOperationException($"Missing production process on edge {edge.From} → {edge.To}");
                var (left, right) = edge.Kind == PlanEdgeKind.Input ? (edge.From, edge.To) : (edge.To, edge.From);
                upstream[right].Add(left);
                downstream[left].Add(right);
            }
            var visited = new HashSet<MaterialKey>();
            var finish = new List<MaterialKey>();
            foreach (var material in materials) Visit(material);
            var component = new Dictionary<MaterialKey, int>();
            var count = 0;
            for (var i = finish.Count - 1; 0 <= i; i--)
                if (!component.ContainsKey(finish[i])) Assign(finish[i], count++);

            var depth = new int[count];
            var targetGroups = new HashSet<int>(targets.Select(t => component[MaterialKey.Item(t.ItemGuid)]));
            for (var pass = 0; pass < count; pass++)
            {
                var changed = false;
                foreach (var edge in result.Edges)
                {
                    var input = edge.Kind == PlanEdgeKind.Input;
                    var (left, right) = input ? (component[edge.From], component[edge.To]) : (component[edge.To], component[edge.From]);
                    var wanted = depth[right] + (input ? 1 : -1);
                    if (left == right || targetGroups.Contains(left) || wanted <= depth[left]) continue;
                    depth[left] = wanted;
                    changed = true;
                }
                if (!changed) break;
            }

            // 列ごとに見つかった順で上から置く（Y 上向きなので下へ行くほど負）
            // Place top-down within each column in discovery order (Y up, so lower rows are negative)
            var positions = saved.Where(node => node.Process is StandardProcessKey && component.ContainsKey(node.Process.Material)).ToDictionary(node => node.Process.Material, node => node.Position);
            var reserved = positions.Values.ToArray();
            foreach (var column in materials.GroupBy(m => depth[component[m]]))
            {
                var row = 0;
                foreach (var material in column)
                {
                    if (positions.ContainsKey(material)) continue;
                    Vector2 candidate;
                    do candidate = new Vector2(-column.Key * ColumnWidth, -row++ * RowHeight);
                    while (reserved.Any(point => Mathf.Abs(point.x - candidate.x) < ColumnWidth && Mathf.Abs(point.y - candidate.y) < RowHeight));
                    positions.Add(material, candidate);
                }
            }
            return positions;

            #region Internal

            void Visit(MaterialKey material)
            {
                if (!visited.Add(material)) return;
                foreach (var next in upstream[material]) Visit(next);
                finish.Add(material);
            }

            void Assign(MaterialKey material, int id)
            {
                if (!component.TryAdd(material, id)) return;
                foreach (var next in downstream[material]) Assign(next, id);
            }

            #endregion
        }
    }
}
