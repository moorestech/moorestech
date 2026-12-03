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
            _byproductsByRecipient = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Byproduct).ToLookup(edge => edge.ToProcess);
            _regenerationByRecipient = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Regeneration).ToLookup(edge => edge.ToProcess);
        }

        // 素材の供給元の矢印（副産物と再生）
        // Supplier arrows into a material (by-products and regeneration)
        public IEnumerable<PlanEdge> SuppliesTo(ProcessKey recipient) => _byproductsByRecipient[recipient].Concat(_regenerationByRecipient[recipient]);

        public double ReceivedPerMinute(ProcessResult process)
        {
            // 矢印は副産物の全産出を持つ。受取は需要を満たした分だけ
            // Edges report gross by-product output; receipts cover demand only
            return Math.Min(process.DemandPerMinute, _byproductsByRecipient[process.Key].Sum(edge => edge.PerMinute));
        }

        // 再生は不足分を上限に割り当て済みなので、矢印の量がそのまま受け取った量
        // Regeneration is already capped by the shortfall, so the arrow amount is what was received
        public double RegeneratedPerMinute(ProcessResult process) => _regenerationByRecipient[process.Key].Sum(edge => edge.PerMinute);

        // 箱と合算一覧の毎分（作った量＋受け取った副産物＋再生で戻った量）の足し算はここだけ
        // The per-minute on boxes and merged rows (produced + received by-products + regenerated) is summed only here
        public double AvailablePerMinute(ProcessResult process) => process.ProducedPerMinute + ReceivedPerMinute(process) + RegeneratedPerMinute(process);
    }
}
