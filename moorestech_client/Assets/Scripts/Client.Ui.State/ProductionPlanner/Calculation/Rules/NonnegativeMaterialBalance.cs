using System;
using System.Linq;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class NonnegativeMaterialBalance
    {
        private const int MaxPivots = 10000;

        internal static bool TrySolve(double[][] netOutputs, double[] required, out MaterialRunRatio[] runs)
            => TrySolve(netOutputs.Select(row => row.Select(MaterialRunRatio.FromDouble).ToArray()).ToArray(),
                required.Select(MaterialRunRatio.FromDouble).ToArray(), out runs);

        internal static bool TrySolve(MaterialRunRatio[][] netOutputs, MaterialRunRatio[] required, out MaterialRunRatio[] runs)
        {
            // phase I: 素材ごとの不足を人工変数に置き、非負／不足ゼロの実行可能解を探す
            // Phase I: introduce shortage variables and find a nonnegative solution with no shortages.
            var rows = required.Length;
            var recipes = netOutputs[0].Length;
            var variables = recipes + rows * 2;
            var basis = new int[rows];
            var tableau = new MaterialRunRatio[rows, variables + 1];
            var costs = new MaterialRunRatio[variables];
            var one = MaterialRunRatio.FromDouble(1d);
            runs = Array.Empty<MaterialRunRatio>();
            for (var row = 0; row < rows; row++)
            {
                var negative = required[row].Sign < 0;
                var sign = negative ? MaterialRunRatio.FromDouble(-1d) : one;
                for (var recipe = 0; recipe < recipes; recipe++) tableau[row, recipe] = sign * netOutputs[row][recipe];
                tableau[row, variables] = sign * required[row];
                tableau[row, recipes + row] = default(MaterialRunRatio) - sign;
                if (negative)
                {
                    basis[row] = recipes + row;
                    continue;
                }
                var shortage = recipes + rows + row;
                tableau[row, shortage] = one;
                costs[shortage] = default(MaterialRunRatio) - one;
                basis[row] = shortage;
            }

            for (var pivot = 0; pivot < MaxPivots; pivot++)
            {
                var entering = FindEntering();
                if (entering < 0)
                {
                    // 元の二進分数で不足がゼロのときだけ採用する
                    // Accept the basis only with zero remaining shortage in the original binary units.
                    runs = new MaterialRunRatio[recipes];
                    for (var row = 0; row < rows; row++)
                    {
                        var value = tableau[row, variables];
                        if (value.Sign < 0 || (basis[row] >= recipes + rows && value.Sign != 0)) return false;
                        if (basis[row] < recipes) runs[basis[row]] = value;
                    }
                    return true;
                }

                var leaving = FindLeaving(entering);
                if (leaving < 0) return false;
                var coefficient = tableau[leaving, entering];
                for (var column = 0; column <= variables; column++) tableau[leaving, column] /= coefficient;
                for (var row = 0; row < rows; row++)
                {
                    if (row == leaving) continue;
                    var factor = tableau[row, entering];
                    if (factor.Sign == 0) continue;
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
                    if (gain.Sign > 0) return column;
                }
                return -1;
            }

            int FindLeaving(int entering)
            {
                var best = -1;
                var minimum = default(MaterialRunRatio);
                for (var row = 0; row < rows; row++)
                {
                    var coefficient = tableau[row, entering];
                    if (coefficient.Sign <= 0) continue;
                    var limit = tableau[row, variables] / coefficient;
                    var comparison = limit.CompareTo(minimum);
                    if (best < 0 || comparison < 0 || (comparison == 0 && basis[row] < basis[best]))
                    {
                        minimum = limit;
                        best = row;
                    }
                }
                return best;
            }

            #endregion
        }

    }
}
