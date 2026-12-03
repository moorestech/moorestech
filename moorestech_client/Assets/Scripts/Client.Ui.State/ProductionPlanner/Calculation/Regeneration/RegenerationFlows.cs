using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生工程が足す需要（使用済み品・燃料）と戻す量（素材）。ソルバーには符号付きの追加流量として渡す
    /// Demand added by regeneration (spent items, fuel) and the amount it returns (materials); fed to the solver as signed extra flows
    /// </summary>
    internal sealed class RegenerationFlows
    {
        private readonly IReadOnlyDictionary<MaterialKey, MaterialRunRatio> _demand;
        private readonly IReadOnlyDictionary<MaterialKey, MaterialRunRatio> _supply;

        internal IEnumerable<MaterialKey> OutputMaterials => _supply.Keys;

        public RegenerationFlows(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> demand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> supply)
        {
            _demand = demand;
            _supply = supply;
        }

        internal MaterialRunRatio DemandOf(MaterialKey material) => _demand.TryGetValue(material, out var amount) ? amount : default;

        internal MaterialRunRatio CreditedSupplyOf(MaterialKey material, ProcessTable table)
            => table.IsAutoChoice(material) ? SupplyOf(material) : default;

        internal MaterialRunRatio UncreditedSupplyOf(MaterialKey material, ProcessTable table)
            => table.IsAutoChoice(material) ? default : SupplyOf(material);

        private MaterialRunRatio SupplyOf(MaterialKey material) => _supply.TryGetValue(material, out var amount) ? amount : default;

        // ソルバーの集計の起点。目標と再生の入力を需要に、再生の戻す量を充当に足す（目標の順を先に保つ）
        // Starting totals for the solvers: targets and regeneration inputs as demand, regeneration returns as credit (target order first)
        internal (Dictionary<MaterialKey, MaterialRunRatio> Demand, Dictionary<MaterialKey, MaterialRunRatio> Credit) SeedTotals(IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var credit = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var target in targets) Add(demand, MaterialKey.Item(target.ItemGuid), MaterialRunRatio.FromDouble(target.PerMinute));
            foreach (var (material, amount) in _demand) Add(demand, material, amount);
            foreach (var (material, amount) in _supply)
            {
                // 手動素材への併産は需要へ充当せず、物理産出として残す
                // Keep co-products of manually sourced materials as physical output outside demand credits.
                if (table.IsAutoChoice(material)) Add(credit, material, amount);
            }
            return (demand, credit);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }
    }
}
