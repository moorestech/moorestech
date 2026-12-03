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
        public static readonly RegenerationFlows None = new(new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>());

        public IReadOnlyDictionary<MaterialKey, MaterialRunRatio> Demand { get; }
        public IReadOnlyDictionary<MaterialKey, MaterialRunRatio> Supply { get; }

        public RegenerationFlows(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> demand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> supply)
        {
            Demand = demand;
            Supply = supply;
        }

        public MaterialRunRatio DemandOf(MaterialKey material) => Demand.TryGetValue(material, out var amount) ? amount : default;
        public MaterialRunRatio SupplyOf(MaterialKey material) => Supply.TryGetValue(material, out var amount) ? amount : default;

        // ソルバーの集計の起点。目標と再生の入力を需要に、再生の戻す量を充当に足す（目標の順を先に保つ）
        // Starting totals for the solvers: targets and regeneration inputs as demand, regeneration returns as credit (target order first)
        internal (Dictionary<MaterialKey, MaterialRunRatio> Demand, Dictionary<MaterialKey, MaterialRunRatio> Credit) SeedTotals(IReadOnlyList<PlanTarget> targets)
        {
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var credit = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var target in targets) Add(demand, MaterialKey.Item(target.ItemGuid), MaterialRunRatio.FromDouble(target.PerMinute));
            foreach (var (material, amount) in Demand) Add(demand, material, amount);
            foreach (var (material, amount) in Supply) Add(credit, material, amount);
            return (demand, credit);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }
    }
}
