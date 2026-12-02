using System.Globalization;
using Client.Localization;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 工程の動力の文言（電気は W、歯車はトルクと回転数）
    /// Process power text (W for electric, torque and rpm for gears)
    /// </summary>
    public static class ProductionPowerText
    {
        public static UiText Of(ProcessPower power)
        {
            if (0d < power.ElectricWatts) return new UiText(LocalizationKeys.Ui.ProductionPlanner.PowerWatts, new[] { new LocalizationTextParam("value", ProductionNumberText.Decimal(power.ElectricWatts)) });
            if (0d < power.GearTorque)
            {
                var parameters = new[] { new LocalizationTextParam("torque", ProductionNumberText.Decimal(power.GearTorque)), new LocalizationTextParam("rpm", power.GearRpm.ToString(CultureInfo.InvariantCulture)) };
                return new UiText(LocalizationKeys.Ui.ProductionPlanner.PowerGear, parameters);
            }
            return UiText.Empty;
        }
    }
}
