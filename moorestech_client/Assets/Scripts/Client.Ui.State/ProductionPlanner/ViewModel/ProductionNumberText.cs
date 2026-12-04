using System;
using System.Globalization;
using System.Numerics;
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
            // BigInteger は double が保持する整数の全桁を十進表記にする
            // BigInteger preserves every represented integer digit in decimal notation
            var count = double.IsFinite(ceiling) ? new BigInteger(ceiling).ToString(culture) : ceiling.ToString(culture);
            var detail = !double.IsFinite(exact) ? exact.ToString(culture) : 1e15 <= exact ? (exact == ceiling ? count : exact.ToString("G17", culture)) : ShortDetail();
            var parameters = new[] { new LocalizationTextParam("count", count), new LocalizationTextParam("exact", detail) };
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.MachineCount, parameters);

            #region Internal

            string ShortDetail()
            {
                // 小数1桁→2桁の順に、切り上げ台数と食い違わない短い方を採る
                // Take 1 then 2 decimals, whichever first agrees with the rounded-up count
                var whole = (decimal)Math.Floor(exact);
                var fraction = (decimal)(exact - (double)whole);
                foreach (var format in new[] { "0.0", "0.00" })
                {
                    var roundedFraction = decimal.Parse(fraction.ToString(format, culture), culture);
                    if (decimal.Ceiling(whole + roundedFraction) != (decimal)ceiling) continue;
                    var integral = whole + decimal.Truncate(roundedFraction);
                    return integral.ToString("0", culture) + (roundedFraction % 1m).ToString(format, culture).Substring(1);
                }

                // 2桁でも整数に丸まるわずかな超過は「整数＋0.01」と出す
                // A tiny excess that still rounds to an integer at 2 decimals reads as integer + 0.01
                return whole.ToString("0", culture) + ".01";
            }

            #endregion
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
