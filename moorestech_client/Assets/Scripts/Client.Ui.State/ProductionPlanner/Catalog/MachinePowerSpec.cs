using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 機械1台の定格の動力（電力・歯車・不要）
    /// Rated drive of one machine (electric, gear or none)
    /// </summary>
    public abstract class MachinePowerSpec
    {
        internal abstract ProcessPower ForMachines(double machines, double multiplier);
    }

    public sealed class NoPowerSpec : MachinePowerSpec
    {
        public static readonly NoPowerSpec Instance = new();

        internal override ProcessPower ForMachines(double machines, double multiplier) => ProcessPower.None;

        private NoPowerSpec()
        {
        }
    }

    public sealed class ElectricPowerSpec : MachinePowerSpec
    {
        public double Watts { get; }

        internal override ProcessPower ForMachines(double machines, double multiplier) => ProcessPower.Electric(machines * Watts * multiplier);

        public ElectricPowerSpec(double watts)
        {
            Watts = watts;
        }
    }

    public sealed class GearPowerSpec : MachinePowerSpec
    {
        internal double Torque { get; }
        internal double Rpm { get; }

        internal override ProcessPower ForMachines(double machines, double multiplier) => ProcessPower.Gear(machines * Torque * multiplier, Rpm);

        public GearPowerSpec(double torque, double rpm)
        {
            Torque = torque;
            Rpm = rpm;
        }
    }
}
