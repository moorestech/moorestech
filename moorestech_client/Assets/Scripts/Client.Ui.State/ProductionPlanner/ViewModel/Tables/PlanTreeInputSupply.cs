using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Ratio = Client.Ui.State.ProductionPlanner.Calculation.MaterialRunRatio;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    // 再生工程が確保した入力の由来を保ち、残った供給を他の枝の需要に応じて按分する
    // Preserve input origins reserved by regeneration and distribute remaining supplies across the other branches.
    internal sealed class PlanTreeInputSupply
    {
        private readonly ILookup<MaterialKey, (MaterialKey Material, Ratio External, Ratio Regenerated)> _reserved;

        internal PlanTreeInputSupply(ProductionPlanResult result)
        {
            _reserved = result.Processes.Where(process => process.IsRegeneration).SelectMany(process => process.Regeneration.Inputs()
                .Select(input => (input.Material, External: input.PerMinute - process.Regeneration.ReusedInputOf(input.Material),
                    Regenerated: process.Regeneration.RegeneratedInputOf(input.Material)))).ToLookup(input => input.Material);
        }

        internal (Ratio Direct, Ratio Ordinary, Ratio Regenerated) Split(MaterialKey material, Ratio amount, Ratio demand, Ratio ordinary, Ratio regenerated,
            Ratio production, RegenerationRun consumer)
        {
            var branch = Minimum(amount, demand);
            var available = ordinary + regenerated;
            if (!_reserved.Contains(material))
            {
                // 割当指定のない素材は従来どおり、副産物を先に使って枝の需要比で配る
                // For unconstrained materials, keep the existing by-product-first allocation proportional to branch demand.
                var byproducts = Portion(branch, Minimum(demand, available), demand);
                return (Portion(branch, Minimum(production, Positive(demand - available)), demand),
                    Portion(byproducts, ordinary, available), Portion(byproducts, regenerated, available));
            }

            var reserved = _reserved[material].Aggregate(default(Ratio), (sum, input) => sum + input.Regenerated);
            var outside = Positive(demand - _reserved[material].Aggregate(default(Ratio), (sum, input) => sum + input.External));
            var remaining = Minimum(outside, Positive(regenerated - reserved));
            var regenShare = consumer == null ? Portion(branch, remaining, outside)
                : Portion(branch, consumer.RegeneratedInputOf(material), consumer.Runs * RegenerationRun.InputPerRun(consumer.Process, material) - consumer.ReusedInputOf(material));

            // 通常の供給元同士では既存の副産物を先に使い、同じ由来の中の設備へは各枝の比で渡す
            // Within ordinary supply, use co-products first and apportion the equipment of each origin among branches.
            var ordinaryDemand = Positive(demand - reserved - remaining);
            var byproductShare = Portion(branch - regenShare, Minimum(ordinaryDemand, ordinary), ordinaryDemand);
            var direct = Portion(branch - regenShare, Minimum(production, Positive(ordinaryDemand - ordinary)), ordinaryDemand);
            return (direct, byproductShare, regenShare);
        }

        internal static Ratio Minimum(Ratio first, Ratio second) => first.CompareTo(second) <= 0 ? first : second;
        internal static Ratio Positive(Ratio amount) => amount.Sign > 0 ? amount : default;
        internal static Ratio Portion(Ratio amount, Ratio part, Ratio total) => total.Sign <= 0 ? default : amount * part / total;
    }
}
