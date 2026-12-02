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

        public static PlanGraphViewModel Build(PlanContext context)
        {
            var result = context.Result;
            var auto = PlanGraphAutoLayout.Layout(result, context.Plan.Targets);
            var selected = SelectedMaterial(context);
            var savedPositions = context.Plan.NodePositions.ToDictionary(node => node.Material, node => node.Position);

            // 前段キーは流入辺の始点
            // Use incoming edge sources as predecessor keys.
            var byproducts = new ProductionByproductFlow(result);
            var incoming = result.Edges.ToLookup(edge => edge.To, edge => edge.From.ToNodeKey());
            var nodes = new List<PlanGraphNodeViewModel>();
            foreach (var process in result.Processes)
            {
                var material = process.Process.Material;
                var position = savedPositions.TryGetValue(material, out var saved) ? saved : auto[material];
                var previous = incoming[material].Distinct().ToList();
                nodes.Add(new PlanGraphNodeViewModel(process, position, auto[material], previous, selected.HasValue && selected.Value.Equals(material), byproducts.ReceivedPerMinute(process)));
            }
            var edges = result.Edges.Select(e => new PlanGraphEdgeViewModel(e.From.ToNodeKey(), e.To.ToNodeKey(), e.PerMinute, e.Belt)).ToList();
            return new PlanGraphViewModel(nodes, edges, result.Status);
        }
    }
}
