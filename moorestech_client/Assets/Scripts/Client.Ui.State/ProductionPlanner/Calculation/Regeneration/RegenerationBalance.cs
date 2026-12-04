using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 需要を解く→余った使用済み品を再生に割り当てる→再生込みで解き直す、を割当が変わらなくなるまで回す
    /// Solve demand, assign spare spent items to regeneration and re-solve with it until the assignment stops changing
    /// </summary>
    internal static class RegenerationBalance
    {
        private const int MaxRounds = 8;

        internal static (DemandSolution Solution, RegenerationRuns Regeneration) Solve(ProductionCatalog catalog, IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var history = new List<(RegenerationRuns Runs, DemandSolution Demand, RegenerationRuns Next)>();
            var checkingTrial = false;
            var fixedPoint = new RegenerationFixedPoint();
            var runs = RegenerationRuns.None;
            var solution = DemandSolver.Solve(targets, table, runs.Flows);
            var ordinary = solution;
            for (var round = 0; round < MaxRounds; round++)
            {
                // silent-ok: 未収束は DemandSolver がログ済み / 画面上部の未収束の帯
                if (solution.Status == DemandSolveStatus.NotConverged) return (solution, runs);
                var next = RegenerationAssignment.Assign(catalog, table, solution, runs);
                if (next.SameAs(runs)) return (solution, next);
                // 試行も通常の割当と同じ1回に数え、次の需要計算と割当で成立を確かめる
                // An inferred rate uses the same round as an ordinary update and is checked by the next solve and assignment.
                fixedPoint.Add(runs, next);
                var opposite = history.FindLast(sample => sample.Runs.SameAs(next) && sample.Next.SameAs(runs));
                history.Add((runs, solution, next));
                RegenerationRuns trial = null;
                if (!checkingTrial)
                {
                    if (opposite.Runs != null)
                    {
                        trial = RegenerationCycleStock.Estimate(table, runs, solution, opposite.Runs, opposite.Demand);
                        if (AlreadyTried(trial)) trial = runs.Midpoint(next);
                    }
                    if (AlreadyTried(trial)) trial = fixedPoint.FindTrial(1);
                    if (AlreadyTried(trial)) trial = fixedPoint.FindTrial(2);
                }
                // 推定値を照合した回は、その供給量で実測した割当を次の候補にする
                // Follow a checked estimate with its measured allocation before inferring another.
                checkingTrial = !AlreadyTried(trial);
                runs = checkingTrial ? trial : next;
                solution = DemandSolver.Solve(targets, table, runs.Flows, solution.Materials);
            }

            // 最後に解いた通常供給でも割当が変わらなければ、上限に達した回で収束した
            // The last ordinary solve can establish convergence at the iteration limit.
            if (solution.Status != DemandSolveStatus.Converged) return (solution, runs);
            var final = RegenerationAssignment.Assign(catalog, table, solution, runs);
            if (final.SameAs(runs)) return (solution, final);

            Debug.LogWarning($"[RegenerationBalance] regeneration assignment did not settle in {MaxRounds} rounds; showing a feasible allocation");
            // 支えられない工程を外し、残った工程が使える供給量で解き直す
            // Drop unsupported runs and recheck supply after solving demand for the remaining runs.
            while (solution.Status == DemandSolveStatus.Converged && 0 < runs.Runs.Count)
            {
                final = RegenerationAssignment.RecheckAtCurrentRates(catalog, table, solution, runs);
                var supported = final.SupportableSubsetOf(runs);
                if (supported.Runs.Count == runs.Runs.Count) return (solution.AtRegenerationRoundLimit(), supported);
                runs = supported;
                solution = DemandSolver.Solve(targets, table, runs.Flows, solution.Materials);
            }
            return (ordinary.AtRegenerationRoundLimit(), RegenerationRuns.None);

            #region Internal

            bool AlreadyTried(RegenerationRuns candidate) => candidate == null || history.Any(sample => sample.Runs.SameAs(candidate));

            #endregion
        }
    }
}
