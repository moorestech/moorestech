using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 計算結果からグラフの箱と矢印を組む（手で動かした箱は保存位置）
    /// Builds graph boxes and arrows from the result (hand-moved boxes use their saved position)
    /// </summary>
    public static class PlanGraphBuilder
    {
        public static PlanGraphViewModel Build(PlanContext context)
        {
            var result = context.Result;
            var auto = PlanGraphAutoLayout.Layout(result, context.Plan.Targets);
            var hasSelection = context.TryGetSelectedProcess(out var selected);

            // 箱の前のキーは、その箱へ入ってくる矢印の出どころ
            // A box's previous keys are the sources of arrows entering it
            var byproducts = new ProductionByproductFlow(result);
            var incoming = result.Edges.ToLookup(edge => edge.To, edge => edge.From.ToNodeKey());
            var nodes = new List<PlanGraphNodeViewModel>();
            foreach (var process in result.Processes)
            {
                var material = process.Process.Material;
                var position = context.Plan.TryGetNodePosition(material, out var saved) ? saved : auto[material];
                var previous = incoming[material].Distinct().ToList();
                nodes.Add(new PlanGraphNodeViewModel(process, position, previous, hasSelection && selected.Equals(material), byproducts.ReceivedPerMinute(process)));
            }
            var edges = result.Edges.Select(e => new PlanGraphEdgeViewModel(e.From.ToNodeKey(), e.To.ToNodeKey(), e.PerMinute, e.Belt)).ToList();
            return new PlanGraphViewModel(nodes, edges, result.Status);
        }
    }
}
