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

        public static UiText MachineCount(double exact, double ceiling)
        {
            // 台数表示例「3台（2.4）」
            // Example machine count: 3 machines (2.4).
            var culture = CultureInfo.InvariantCulture;
            var count = ceiling.ToString("G17", culture);
            var detail = exact.ToString(1e15 <= exact ? "G17" : "0.0", culture);
            if (Math.Ceiling(double.Parse(detail, culture)) != double.Parse(count, culture))
                detail = exact.ToString("R", culture);
            var parameters = new[] { new LocalizationTextParam("count", count), new LocalizationTextParam("exact", detail) };
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.MachineCount, parameters);
        }

        // 整数は整数で、それ以外は小数2桁まで
        // Integers as integers, otherwise up to two decimals
        public static string Decimal(double value)
        {
            if (1e15 <= Math.Abs(value) || (value != 0d && Math.Abs(value) < 0.005d)) return value.ToString("G3", CultureInfo.InvariantCulture);
            return Math.Abs(value - Math.Round(value)) < 1e-9 ? Math.Round(value).ToString(CultureInfo.InvariantCulture) : value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
