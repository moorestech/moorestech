using System;
using System.Linq;
using System.Numerics;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class MaterialBalanceBasis
    {
        internal static bool TryResolve(double[][] outputs, double[] demand, int[] basis, out MaterialRunRatio[] rates)
        {
            var rows = demand.Length;
            var recipes = outputs[0].Length;
            rates = Enumerable.Repeat(new MaterialRunRatio(0, 1), recipes).ToArray();
            var equations = new BigInteger[rows, rows + 1];
            for (var row = 0; row < rows; row++)
            {
                // 選ばれた基底を丸める前の制約から復元する。余剰は負、不足は正の係数
                // Rebuild the chosen basis from the original constraints, subtracting surplus and adding shortage.
                for (var col = 0; col < rows; col++)
                {
                    var variable = basis[col];
                    var coefficient = variable < recipes ? outputs[row][variable]
                        : variable == recipes + row ? -1d : variable == recipes + rows + row ? 1d : 0d;
                    equations[row, col] = ScaledInteger(coefficient);
                }
                equations[row, rows] = ScaledInteger(demand[row]);
                ReduceRow(row);
            }

            // 整数の行基本変形で相殺し、真の不足と演算誤差を区別する
            // Eliminate with integers so an actual shortage cannot be hidden by cancellation roundoff.
            for (var pivot = 0; pivot < rows; pivot++)
            {
                var source = pivot;
                while (source < rows && equations[source, pivot].IsZero) source++;
                if (source == rows) return false;
                if (source != pivot)
                {
                    for (var col = 0; col <= rows; col++)
                        (equations[pivot, col], equations[source, col]) = (equations[source, col], equations[pivot, col]);
                }
                for (var row = 0; row < rows; row++)
                {
                    var factor = equations[row, pivot];
                    if (row == pivot || factor.IsZero) continue;
                    for (var col = 0; col <= rows; col++)
                        equations[row, col] = equations[row, col] * equations[pivot, pivot] - equations[pivot, col] * factor;
                    ReduceRow(row);
                }
            }

            for (var row = 0; row < rows; row++)
            {
                var denominator = equations[row, row];
                var numerator = equations[row, rows] * denominator.Sign;
                if (numerator.Sign < 0 || (recipes + rows <= basis[row] && !numerator.IsZero)) return false;
                if (basis[row] < recipes) rates[basis[row]] = new MaterialRunRatio(numerator, BigInteger.Abs(denominator));
            }
            return true;

            #region Internal

            void ReduceRow(int row)
            {
                var common = BigInteger.Zero;
                for (var col = 0; col <= rows; col++) common = BigInteger.GreatestCommonDivisor(common, equations[row, col]);
                if (common.IsZero || common.IsOne) return;
                for (var col = 0; col <= rows; col++) equations[row, col] /= common;
            }

            #endregion
        }

        // 最小の正のdoubleを共通単位にし、有限の入力を誤差なく整数に写す
        // Use the smallest positive double as a common unit for all finite coefficients.
        private static BigInteger ScaledInteger(double value)
        {
            var bits = BitConverter.DoubleToInt64Bits(value);
            var exponent = (int)((bits >> 52) & 0x7ff);
            var fraction = bits & 0x000fffffffffffffL;
            var magnitude = exponent == 0 ? fraction : new BigInteger(fraction | (1L << 52)) << (exponent - 1);
            return bits < 0 ? -magnitude : magnitude;
        }
    }

    internal readonly struct MaterialRunRatio
    {
        private readonly BigInteger _numerator;
        private readonly BigInteger _denominator;

        internal MaterialRunRatio(BigInteger numerator, BigInteger denominator)
        {
            _numerator = numerator;
            _denominator = denominator;
        }

        internal double Runs => Rounded(_numerator, _denominator);

        internal double MachineCount(double cycleTicks)
        {
            // 整数台の候補が元の制約から求めた稼働量を賄えるか、丸める前に比較する
            // Check the candidate whole-machine capacity against the original exact run requirement.
            var numerator = _numerator * new BigInteger(cycleTicks);
            var denominator = _denominator * (60 * Core.Update.GameUpdater.TicksPerSecond);
            var count = Rounded(numerator, denominator);
            if (!double.IsFinite(count) || count != Math.Floor(count) || numerator <= new BigInteger(count) * denominator) return count;
            return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(count) + 1);
        }

        private static double Rounded(BigInteger numerator, BigInteger denominator)
        {
            if (numerator.IsZero) return 0d;
            // 分子・分母を個別にdouble化せず、商の有効53bitで最近接偶数へ丸める
            // Round the quotient to nearest-even at 53 bits without converting either operand to double first.
            var exponent = 8 * (numerator.ToByteArray().Length - denominator.ToByteArray().Length) + 8;
            while (numerator << Math.Max(0, -exponent) < denominator << Math.Max(0, exponent)) exponent--;
            var shift = Math.Max(-1074, exponent - 52);
            var divisor = denominator << Math.Max(0, shift);
            var quotient = BigInteger.DivRem(numerator << Math.Max(0, -shift), divisor, out var remainder);
            if (divisor < remainder * 2 || (divisor == remainder * 2 && !quotient.IsEven)) quotient++;
            return Math.Max(double.Epsilon, (double)quotient * Math.Pow(2d, shift));
        }
    }
}
