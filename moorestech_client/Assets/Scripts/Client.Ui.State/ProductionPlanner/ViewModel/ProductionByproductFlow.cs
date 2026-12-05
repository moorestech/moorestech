using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    internal sealed class ProductionByproductFlow
    {
        private readonly ILookup<ProcessKey, PlanEdge> _byproductsByRecipient;
        private readonly ILookup<ProcessKey, PlanEdge> _regenerationByRecipient;

        public ProductionByproductFlow(ProductionPlanResult result)
        {
            _byproductsByRecipient = result.Edges.Where(edge => edge.CreditsDemand && edge.Kind == PlanEdgeKind.Byproduct).ToLookup(edge => edge.ToProcess);
            _regenerationByRecipient = result.Edges.Where(edge => edge.CreditsDemand && edge.Kind == PlanEdgeKind.Regeneration).ToLookup(edge => edge.ToProcess);
        }

        // 素材の供給元の矢印（副産物と再生）
        // Supplier arrows into a material (by-products and regeneration)
        public IEnumerable<PlanEdge> SuppliesTo(ProcessKey recipient) => _byproductsByRecipient[recipient].Concat(_regenerationByRecipient[recipient]);

        public (double ReceivedByproduct, double Available) Summarize(ProcessResult process)
        {
            // 矢印は副産物の全産出を持つ。受取は需要を満たした分だけ
            // Edges report gross by-product output; receipts cover demand only
            var byproduct = Math.Min(process.DemandPerMinute, _byproductsByRecipient[process.Key].Sum(edge => edge.PerMinute));
            // 再生の辺は不足への充当量を持つ
            // Regeneration edges carry the amount credited against the shortfall.
            var regeneration = _regenerationByRecipient[process.Key].Sum(edge => edge.PerMinute);
            return (byproduct, process.ProducedPerMinute + byproduct + regeneration);
        }
    }
}
