using Mooresmaster.Model.GearConsumptionModule;

namespace Game.Gear.Simulation
{
    // 要求トルクの式の係数。歯車網の計算と全量の送受信が同じ値を使う
    // Coefficients of the required-torque formula, shared by the gear simulation and the full-state wire form
    public readonly struct GearSimConsumption
    {
        // 消費しない歯車(発電機・消費設定の無いシャフト)
        // A gear that consumes nothing (generators and shafts without a consumption setting)
        public static readonly GearSimConsumption None = new(false, 0f, 0f, 0f, 0f, 0f);

        public readonly bool IsEnabled;
        public readonly float BaseRpm;
        public readonly float MinimumRpm;
        public readonly float BaseTorque;
        public readonly float TorqueExponentUnder;
        public readonly float TorqueExponentOver;

        public GearSimConsumption(bool isEnabled, float baseRpm, float minimumRpm, float baseTorque, float torqueExponentUnder, float torqueExponentOver)
        {
            IsEnabled = isEnabled;
            BaseRpm = baseRpm;
            MinimumRpm = minimumRpm;
            BaseTorque = baseTorque;
            TorqueExponentUnder = torqueExponentUnder;
            TorqueExponentOver = torqueExponentOver;
        }

        // マスタの消費設定から係数を写す。発電側は消費設定を持たない(null)ので None になる
        // Copies the coefficients from the master consumption; generators carry none (null) and map to None
        public static GearSimConsumption FromMaster(GearConsumption consumption)
        {
            if (consumption == null) return None;
            return new GearSimConsumption(true, consumption.BaseRpm, consumption.MinimumRpm, consumption.BaseTorque, consumption.TorqueExponentUnder, consumption.TorqueExponentOver);
        }
    }
}
