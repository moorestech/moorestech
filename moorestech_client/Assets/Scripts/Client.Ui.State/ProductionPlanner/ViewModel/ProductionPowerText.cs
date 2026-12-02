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
                return new UiText(LocalizationKeys.Ui.ProductionPlanner.GearPower, new[] { new LocalizationTextParam("total", ProductionNumberText.Decimal(power.GearTorque * power.GearRpm)), new LocalizationTextParam("detail", $"{ProductionNumberText.Decimal(power.GearTorque)}@{power.GearRpm.ToString(CultureInfo.InvariantCulture)}rpm") });
            }
            return UiText.Empty;
        }
    }
}
