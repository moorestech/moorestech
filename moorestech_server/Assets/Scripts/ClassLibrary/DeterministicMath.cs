using System;

namespace ClassLibrary
{
    // 四則演算・比較・整数演算だけで組んだ数値計算。実行環境の数学ライブラリ(Math.Pow 等)を呼ばないので、サーバーとクライアントが別の実行形態でも同じビット列になる
    // Numeric routines built only from the four arithmetic operations, comparisons and integer operations; no platform math library (Math.Pow etc.) is called, so server and client produce the same bits across runtimes
    // 反復回数は入力によらず固定(収束判定で打ち切らない)。計算は double で行い、最後に float へ丸める
    // Iteration counts are fixed regardless of input (no convergence cut-off); the computation runs in double and rounds to float at the end
    public static class DeterministicMath
    {
        private const double Ln2 = 0.6931471805599453;
        private const double Sqrt2 = 1.4142135623730951;
        private const int LogSeriesTerms = 14;
        private const int ExpSeriesTerms = 20;

        // x の exponent 乗。x が 0 以下または NaN のときは 0(ただし exponent が 0 なら 1)、x が正の無限大のときは exponent が正なら無限大・負なら 0
        // x to the power exponent; 0 for x at or below zero or NaN (but 1 when exponent is 0), and for positive infinity: infinity when exponent is positive, 0 when negative
        public static float Pow(float x, float exponent)
        {
            if (exponent == 0f) return 1f;
            if (!(0f < x)) return 0f;
            if (float.IsPositiveInfinity(x)) return 0f < exponent ? float.PositiveInfinity : 0f;
            if (exponent == 1f) return x;
            if (x == 1f) return 1f;
            return (float)Exp(exponent * Log(x));
        }

        // 自然対数。x = m × 2^k (m は √2/2 から √2) に分け、ln(m) を 2·atanh((m-1)/(m+1)) の級数で出す
        // Natural logarithm: split x = m × 2^k with m between √2/2 and √2, and get ln(m) from the series of 2·atanh((m-1)/(m+1))
        private static double Log(double x)
        {
            // 正の有限の float は double では必ず正規化数なので、指数部と仮数部をビットから直接取り出せる
            // A positive finite float is always a normal double, so exponent and mantissa come straight from the bits
            var bits = BitConverter.DoubleToInt64Bits(x);
            var k = (int)((bits >> 52) & 0x7FF) - 1023;
            var m = BitConverter.Int64BitsToDouble((bits & 0x000FFFFFFFFFFFFFL) | 0x3FF0000000000000L);
            if (Sqrt2 < m)
            {
                m /= 2.0;
                k++;
            }

            var t = (m - 1.0) / (m + 1.0);
            var t2 = t * t;
            var sum = 0.0;
            for (var i = LogSeriesTerms - 1; 0 <= i; i--) sum = sum * t2 + 1.0 / (2 * i + 1);
            return k * Ln2 + 2.0 * t * sum;
        }

        // 指数関数。y = n·ln2 + r (|r| は ln2/2 以下) に分け、e^r をテイラー級数で出してから 2^n を掛ける
        // Exponential: split y = n·ln2 + r with |r| at most ln2/2, get e^r from its Taylor series, then multiply by 2^n
        private static double Exp(double y)
        {
            // float に収まらない範囲は級数を回さずに答える
            // Outside what a float can hold, answer without running the series
            if (200.0 < y) return double.PositiveInfinity;
            if (y < -200.0) return 0.0;

            var q = y / Ln2;
            var n = (long)(q < 0.0 ? q - 0.5 : q + 0.5);
            var r = y - n * Ln2;
            var sum = 1.0;
            for (var i = ExpSeriesTerms; 1 <= i; i--) sum = 1.0 + sum * r / i;

            // 2^n は指数部のビットを直接組んで作る。n を半分ずつ2回に分けて掛け、途中の値が double の範囲を出ないようにする
            // 2^n is built straight from exponent bits; n is applied in two halves so no intermediate leaves the double range
            var half = n / 2;
            return sum * PowerOfTwo(half) * PowerOfTwo(n - half);
        }

        private static double PowerOfTwo(long exponent)
        {
            return BitConverter.Int64BitsToDouble((exponent + 1023) << 52);
        }
    }
}
