using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程1つの動力（電気は W、歯車はトルクと回転数）
    /// One process's drive (electric W, gear torque and rpm)
    /// </summary>
    public sealed class ProcessPower
    {
        public static readonly ProcessPower None = new(0d, 0d, 0d);

        public double ElectricWatts { get; }
        internal double GearTorque { get; }
        internal double GearRpm { get; }

        internal static ProcessPower Electric(double watts) => new(watts, 0d, 0d);
        internal static ProcessPower Gear(double torque, double rpm) => new(0d, torque, rpm);

        private ProcessPower(double electricWatts, double gearTorque, double gearRpm)
        {
            ElectricWatts = electricWatts;
            GearTorque = gearTorque;
            GearRpm = gearRpm;
        }
    }

    /// <summary>
    /// 工程1つの計算結果（毎分量・台数・動力・余剰）
    /// One process's result (per-minute amounts, machine count, drive, surplus)
    /// </summary>
    public sealed class ProcessResult
    {
        public ResolvedProcess Process { get; }
        public MaterialKey EquipmentOwner { get; }
        public double ProducedPerMinute { get; }
        public double DemandPerMinute { get; }
        internal MaterialRunRatio ExactProducedPerMinute { get; }
        internal MaterialRunRatio ExactDemandPerMinute { get; }
        public double SurplusPerMinute { get; }
        public double MachineCount { get; }
        internal ProcessModifiers Modifiers { get; }
        public ProcessPower Power { get; }
        public bool IsTarget { get; }
        public bool IsAutoCycleFallback => Process is RecipeProcess { IsAutoCycleFallback: true };

        public ProcessResult(ResolvedProcess process, MaterialKey equipmentOwner, double producedPerMinute, double demandPerMinute, double surplusPerMinute, double machineCount, ProcessModifiers modifiers, ProcessPower power, bool isTarget)
        {
            Process = process;
            EquipmentOwner = equipmentOwner;
            ProducedPerMinute = producedPerMinute;
            DemandPerMinute = demandPerMinute;
            ExactProducedPerMinute = double.IsFinite(producedPerMinute) ? MaterialRunRatio.FromDouble(producedPerMinute) : default;
            ExactDemandPerMinute = double.IsFinite(demandPerMinute) ? MaterialRunRatio.FromDouble(demandPerMinute) : default;
            SurplusPerMinute = surplusPerMinute;
            MachineCount = machineCount;
            Modifiers = modifiers;
            Power = power;
            IsTarget = isTarget;
        }

        internal ProcessResult(ResolvedProcess process, MaterialKey equipmentOwner, MaterialRunRatio producedPerMinute, MaterialRunRatio demandPerMinute,
            double surplusPerMinute, double machineCount, ProcessModifiers modifiers, ProcessPower power, bool isTarget)
            : this(process, equipmentOwner, producedPerMinute.Runs, demandPerMinute.Runs, surplusPerMinute, machineCount, modifiers, power, isTarget)
        {
            ExactProducedPerMinute = producedPerMinute;
            ExactDemandPerMinute = demandPerMinute;
        }

        // 切り上げは ProcessMachineMath の 1 か所（表・右の列・電力と同じ式）
        // Rounding up goes through ProcessMachineMath (the same rule as tables, the side column and power)
        public double MachineCountCeiling => ProcessMachineMath.Ceiling(MachineCount);
    }
}
