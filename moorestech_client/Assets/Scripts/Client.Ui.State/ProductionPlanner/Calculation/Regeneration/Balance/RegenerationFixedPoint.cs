using System.Collections.Generic;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal sealed class RegenerationFixedPoint
    {
        private readonly List<(RegenerationRuns Before, RegenerationRuns After)> _samples = new();

        internal void Add(RegenerationRuns before, RegenerationRuns after)
        {
            // 工程の並びが変わったときは、別の割当の傾きを混ぜない
            // Restart the samples when the process sequence changes.
            if (!before.SameRecipesAs(after))
            {
                _samples.Clear();
                return;
            }
            _samples.Add((before, after));
        }

        internal RegenerationRuns FindTrial(int stride)
        {
            var count = (_samples.Count + stride - 1) / stride;
            if (count < 2) return null;
            var latest = _samples[_samples.Count - 1].Before;
            var rates = latest.Runs.Count;
            var system = new MaterialRunRatio[rates + 1, count + 1];
            var one = MaterialRunRatio.FromDouble(1d);
            // 残差の加重和をゼロ、重みの和を1とする厳密な連立方程式を作る
            // Solve for affine weights whose weighted assignment residual is exactly zero.
            for (var column = 0; column < count; column++)
            {
                var sample = _samples[_samples.Count - 1 - column * stride];
                system[0, column] = one;
                for (var row = 0; row < rates; row++)
                    system[row + 1, column] = sample.After.Runs[row].Runs - sample.Before.Runs[row].Runs;
            }
            system[0, count] = one;
            if (!TrySolve(system, out var weights)) return null;

            var runs = new RegenerationRun[rates];
            for (var row = 0; row < rates; row++)
            {
                var amount = default(MaterialRunRatio);
                for (var col = 0; col < count; col++) amount += _samples[_samples.Count - 1 - col * stride].Before.Runs[row].Runs * weights[col];
                if (amount.Sign <= 0) return null;
                runs[row] = latest.Runs[row].WithRuns(amount);
            }
            return new RegenerationRuns(runs);
        }

        private static bool TrySolve(MaterialRunRatio[,] system, out MaterialRunRatio[] weights)
        {
            var rows = system.GetLength(0);
            var columns = system.GetLength(1) - 1;
            var pivots = new List<int>();
            // 列ごとに非ゼロの行を選び、ほかの行の同じ列を消去する
            // Pivot on a nonzero entry in each column and clear that column in the other rows.
            for (var col = 0; col < columns && pivots.Count < rows; col++)
            {
                var row = pivots.Count;
                var pivot = row;
                while (pivot < rows && system[pivot, col].Sign == 0) pivot++;
                if (pivot == rows) continue;
                for (var i = col; i <= columns; i++)
                    (system[row, i], system[pivot, i]) = (system[pivot, i], system[row, i]);

                var scale = system[row, col];
                for (var i = col; i <= columns; i++) system[row, i] /= scale;
                for (var other = 0; other < rows; other++)
                {
                    if (other == row) continue;
                    var factor = system[other, col];
                    if (factor.Sign == 0) continue;
                    for (var i = col; i <= columns; i++) system[other, i] -= factor * system[row, i];
                }
                pivots.Add(col);
            }

            // 自由変数はゼロ。消去後に定数だけが残る行があれば候補を作れない
            // Set free weights to zero. A remaining constant-only row rules out a candidate.
            weights = new MaterialRunRatio[columns];
            for (var row = pivots.Count; row < rows; row++)
                if (system[row, columns].Sign != 0) return false;
            for (var row = 0; row < pivots.Count; row++)
                weights[pivots[row]] = system[row, columns];
            return true;
        }
    }
}
