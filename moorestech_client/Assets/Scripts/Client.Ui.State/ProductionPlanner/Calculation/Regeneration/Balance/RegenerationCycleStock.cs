using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class RegenerationCycleStock
    {
        internal static RegenerationRuns Estimate(ProcessTable table, RegenerationRuns first, DemandSolution firstDemand,
            RegenerationRuns second, DemandSolution secondDemand)
        {
            var firstRates = first.Runs.ToDictionary(run => run.Key);
            var secondRates = second.Runs.ToDictionary(run => run.Key);
            var firstSupply = new RegenerationOrdinarySupply(firstDemand, table);
            var secondSupply = new RegenerationOrdinarySupply(secondDemand, table);
            var trial = new List<RegenerationRun>();

            // 片端で停止する工程の回数は0。稼働する側のレシピで両端を対応付ける
            // Match runs by recipe across the cycle, using zero where an endpoint leaves a process idle.
            foreach (var key in firstRates.Keys.Union(secondRates.Keys))
            {
                firstRates.TryGetValue(key, out var left);
                secondRates.TryGetValue(key, out var right);
                // silent-ok: 違うレベルのレシピは同じ収支で補間できない / 通常の割当を続け、未収束なら画面に通知する
                if (left != null && right != null && left.Process.Recipe != right.Process.Recipe) return null;
                var model = left ?? right;
                var from = left?.Runs ?? default;
                var to = right?.Runs ?? default;
                var amount = (from + to) / MaterialRunRatio.FromDouble(2d);

                // 在庫が余る側と不足する側の実測から、各回収原料がちょうど尽きる加工量を求める
                // Interpolate signed end stocks to predict the rate at which each spent ingredient is fully used.
                MaterialRunRatio? limited = null;
                foreach (var material in model.SpentInputs)
                {
                    var a = Net(firstSupply, firstDemand, first, material);
                    var b = Net(secondSupply, secondDemand, second, material);
                    if (a.Sign == b.Sign) continue;
                    var intersection = from + (to - from) * a / (a - b);
                    if (!limited.HasValue || intersection.CompareTo(limited.Value) < 0) limited = intersection;
                }
                amount = limited ?? amount;
                if (0 < amount.Sign) trial.Add(model.WithRuns(amount));
            }
            return new RegenerationRuns(trial);

            #region Internal

            MaterialRunRatio Net(RegenerationOrdinarySupply ordinary, DemandSolution demand, RegenerationRuns runs, MaterialKey material)
            {
                demand.ExactDemand.TryGetValue(material, out var totalDemand);
                return ordinary.CreditOf(material) - runs.Flows.CreditedSupplyOf(material, table) - totalDemand;
            }

            #endregion
        }
    }
}
