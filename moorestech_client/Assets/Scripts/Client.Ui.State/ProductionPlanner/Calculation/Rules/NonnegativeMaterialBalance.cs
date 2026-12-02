using System;
using System.Linq;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class NonnegativeMaterialBalance
    {
        private const double CoefficientTolerance = 1e-12;
        private const double BalanceTolerance = 1e-9;
        private const int MaxPivots = 10000;

        internal static bool TrySolve(double[][] netOutputs, double[] required, out double[] runs)
        {
            // phase I: 素材ごとの不足を人工変数に置き、非負／不足ゼロの実行可能解を探す
            // Phase I: introduce shortage variables and find a nonnegative solution with no shortages.
            var rows = required.Length;
            var recipes = netOutputs[0].Length;
            var variables = recipes + rows * 2;
            var basis = new int[rows];
            var tableau = new double[rows, variables + 1];
            var costs = new double[variables];
            runs = new double[recipes];
            for (var row = 0; row < rows; row++)
            {
                if (double.IsNaN(required[row]) || double.IsInfinity(required[row])) return false;
                var sign = required[row] >= 0d ? 1d : -1d;
                var scale = netOutputs[row].Select(Math.Abs).Max();
                if (scale == 0d || double.IsNaN(scale) || double.IsInfinity(scale)) return false;
                for (var recipe = 0; recipe < recipes; recipe++) tableau[row, recipe] = sign * netOutputs[row][recipe] / scale;
                tableau[row, variables] = Math.Abs(required[row]) / scale;
                if (double.IsInfinity(tableau[row, variables])) return false;

                tableau[row, recipes + row] = -sign;
                if (sign < 0d)
                {
                    basis[row] = recipes + row;
                    continue;
                }
                var shortage = recipes + rows + row;
                tableau[row, shortage] = 1d;
                costs[shortage] = -1d;
                basis[row] = shortage;
            }

            for (var pivot = 0; pivot < MaxPivots; pivot++)
            {
                var entering = FindEntering();
                if (entering < 0)
                {
                    for (var row = 0; row < rows; row++)
                    {
                        if (basis[row] < recipes) runs[basis[row]] = tableau[row, variables];
                    }
                    return MeetsDemand(netOutputs, required, runs);
                }

                var leaving = FindLeaving(entering);
                if (leaving < 0) return false;
                var coefficient = tableau[leaving, entering];
                for (var column = 0; column <= variables; column++) tableau[leaving, column] /= coefficient;
                for (var row = 0; row < rows; row++)
                {
                    if (row == leaving) continue;
                    var factor = tableau[row, entering];
                    for (var column = 0; column <= variables; column++) tableau[row, column] -= factor * tableau[leaving, column];
                }
                basis[leaving] = entering;
            }
            return false;

            #region Internal

            int FindEntering()
            {
                // 同点は変数番号の順（Bland則）にして縮退時の巡回を避ける
                // Use Bland's smallest-index rule to avoid cycling on degenerate pivots.
                for (var column = 0; column < variables; column++)
                {
                    if (basis.Contains(column)) continue;
                    var gain = costs[column];
                    for (var row = 0; row < rows; row++) gain -= costs[basis[row]] * tableau[row, column];
                    if (gain > CoefficientTolerance) return column;
                }
                return -1;
            }

            int FindLeaving(int entering)
            {
                var best = -1;
                var minimum = double.PositiveInfinity;
                for (var row = 0; row < rows; row++)
                {
                    var coefficient = tableau[row, entering];
                    if (coefficient <= CoefficientTolerance) continue;
                    var limit = tableau[row, variables] / coefficient;
                    if (limit < minimum || (limit == minimum && best >= 0 && basis[row] < basis[best]))
                    {
                        minimum = limit;
                        best = row;
                    }
                }
                return best;
            }

            #endregion
        }

        internal static bool ExceedsBalanceTolerance(double required, double available)
            => required - available > BalanceTolerance * Math.Max(Math.Abs(required), Math.Abs(available));

        private static bool MeetsDemand(double[][] netOutputs, double[] required, double[] runs)
        {
            if (runs.Any(rate => rate < 0d || double.IsNaN(rate) || double.IsInfinity(rate))) return false;
            for (var row = 0; row < required.Length; row++)
            {
                var actual = 0d;
                for (var column = 0; column < runs.Length; column++) actual += netOutputs[row][column] * runs[column];
                if (!double.IsFinite(actual) || ExceedsBalanceTolerance(required[row], actual)) return false;
            }
            return true;
        }
    }
}
