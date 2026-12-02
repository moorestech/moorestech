using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 原料の取り方（採掘機・ポンプ）。鉱脈がある前提の1台あたり毎分量
    /// How a raw material is obtained (miner or pump); per-machine rate assuming a vein is present
    /// </summary>
    public sealed class ProductionSource
    {
        public ProductionMachine Machine { get; }
        public MaterialKey Material { get; }
        public double PerMinutePerMachine => CapacityNumerator / CapacityDivisor;
        internal double CapacityNumerator { get; }
        internal double CapacityDivisor { get; }

        public ProductionSource(ProductionMachine machine, MaterialKey material, double perMinutePerMachine)
            : this(machine, material, perMinutePerMachine, 1d)
        {
        }

        internal ProductionSource(ProductionMachine machine, MaterialKey material, double numerator, double divisor)
        {
            Machine = machine;
            Material = material;
            CapacityNumerator = numerator;
            CapacityDivisor = divisor;
        }
    }
}
