using System;
using System.Globalization;
using Client.Localization;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 生産計画の数の文言（毎分量・台数）
    /// Planner number texts (per-minute amounts and machine counts)
    /// </summary>
    public static class ProductionNumberText
    {
        public static UiText PerMinute(double perMinute)
        {
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.PerMinute, new[] { new LocalizationTextParam("value", Decimal(perMinute)) });
        }

        public static UiText ReceivedByproductPerMinute(double perMinute)
        {
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.ReceivedByproductPerMinute, new[] { new LocalizationTextParam("value", Decimal(perMinute)) });
        }

        public static UiText MachineCount(double exact, int ceiling)
        {
            // 「3台（2.4）」: 切り上げと小数1桁を併記する
            // "3 machines (2.4)": the rounded-up count with one decimal
            var parameters = new[] { new LocalizationTextParam("count", ceiling.ToString(CultureInfo.InvariantCulture)), new LocalizationTextParam("exact", exact.ToString("0.0", CultureInfo.InvariantCulture)) };
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.MachineCount, parameters);
        }

        // 整数は整数で、それ以外は小数2桁まで
        // Integers as integers, otherwise up to two decimals
        public static string Decimal(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 1e-9 ? Math.Round(value).ToString(CultureInfo.InvariantCulture) : value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
