using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    internal sealed class ProductionByproductFlow
    {
        private readonly ILookup<MaterialKey, PlanEdge> _byRecipient;

        public ProductionByproductFlow(ProductionPlanResult result)
        {
            _byRecipient = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Byproduct).ToLookup(edge => edge.To);
        }

        public IEnumerable<PlanEdge> EdgesTo(MaterialKey recipient) => _byRecipient[recipient];

        public double ReceivedPerMinute(ProcessResult process)
        {
            // 矢印は副産物の全産出を持つ。受取は需要を満たした分だけ
            // Edges report gross by-product output; receipts cover demand only
            return Math.Min(process.DemandPerMinute, AvailablePerMinute(process));
        }

        public double UsedOutputShare(ProcessResult process)
        {
            var available = AvailablePerMinute(process);
            return 0d < available ? Math.Min(1d, process.DemandPerMinute / available) : 0d;
        }

        private double AvailablePerMinute(ProcessResult process) => EdgesTo(process.Process.Material).Sum(edge => edge.PerMinute);
    }
}
