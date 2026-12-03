using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 計算結果から箱と矢印を生成／移動済みの箱は保存位置を使用
    /// Build nodes and edges from the result / Keep saved positions for moved nodes
    /// </summary>
    public static class PlanGraphBuilder
    {
        public static MaterialKey? SelectedMaterial(PlanContext context) =>
            context.TryGetSelectedProcess(out var material) ? material : null;

        public static IReadOnlyDictionary<ProcessKey, UnityEngine.Vector2> Positions(PlanContext context) =>
            PlanGraphAutoLayout.Layout(context.Result, context.Plan.Targets, context.Plan.NodePositions);

        public static PlanGraphViewModel Build(PlanContext context)
        {
            var result = context.Result;
            var positions = Positions(context);
            var selected = SelectedMaterial(context);

            // 前段キーは流入辺の始点
            // Use incoming edge sources as predecessor keys.
            var byproducts = new ProductionByproductFlow(result);
            var incoming = result.Edges.ToLookup(edge => edge.ToProcess, edge => edge.FromProcess.ToNodeKey());
            var nodes = new List<PlanGraphNodeViewModel>();
            foreach (var process in result.Processes)
            {
                // 選択は Task 6 で工程キーにする。ここでは素材の選択を通常工程に当てる
                // Selection becomes a process key in Task 6; here the material selection highlights the standard process
                var key = process.Key;
                var previous = incoming[key].Distinct().ToList();
                var isSelected = selected.HasValue && key.Equals(ProcessKey.Standard(selected.Value));
                nodes.Add(new PlanGraphNodeViewModel(process, positions[key], previous, isSelected, byproducts.ReceivedPerMinute(process), byproducts.RegeneratedPerMinute(process), byproducts.AvailablePerMinute(process)));
            }
            var edges = result.Edges.Select(e => new PlanGraphEdgeViewModel(e.FromProcess.ToNodeKey(), e.ToProcess.ToNodeKey(), e.PerMinute, e.Belt)).ToList();
            return new PlanGraphViewModel(nodes, edges, result.Status);
        }
    }
}
