namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 機械1台の定格の動力（電力・歯車・不要）
    /// Rated drive of one machine (electric, gear or none)
    /// </summary>
    public abstract class MachinePowerSpec
    {
    }

    public sealed class NoPowerSpec : MachinePowerSpec
    {
        public static readonly NoPowerSpec Instance = new();

        private NoPowerSpec()
        {
        }
    }

    public sealed class ElectricPowerSpec : MachinePowerSpec
    {
        public double Watts { get; }

        public ElectricPowerSpec(double watts)
        {
            Watts = watts;
        }
    }

    public sealed class GearPowerSpec : MachinePowerSpec
    {
        public double Torque { get; }
        public double Rpm { get; }

        public GearPowerSpec(double torque, double rpm)
        {
            Torque = torque;
            Rpm = rpm;
        }
    }
}
