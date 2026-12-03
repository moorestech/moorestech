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
        private const int EndpointProbeDivisor = 256;

        internal static (DemandSolution Solution, RegenerationRuns Regeneration) Solve(ProductionCatalog catalog, IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            RegenerationRuns previous = null;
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
                // 収支から推定した候補と2周期の中間は、通常需要と割当を解き直して照合する
                // Re-solve ordinary demand and assignment before accepting an inferred balance or a two-cycle midpoint.
                fixedPoint.Add(runs, next);
                if (Verify(fixedPoint.FindTrial(1), null) is {} confirmed) return confirmed;
                // 制約の異なる側を交互に通るときは、1回おきの残差も照合する
                // Try every other residual as well when the iteration alternates between constraints.
                if (Verify(fixedPoint.FindTrial(2), null) is {} alternating) return alternating;
                if (previous != null && next.SameAs(previous) && VerifyCycle(runs, next) is {} cycle) return cycle;

                previous = runs;
                runs = next;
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

            (DemandSolution, RegenerationRuns)? VerifyCycle(RegenerationRuns first, RegenerationRuns second)
            {
                var midpoint = first.Midpoint(second);
                if (midpoint == null) return null;
                // 周期の端で工程が消えても、内側の割当を測れば同じ工程の収支を求められる
                // Probe inside the cycle to find matching assignments even when a process disappears at an endpoint.
                var probes = new RegenerationFixedPoint();
                if (Verify(midpoint, probes) is {} center) return center;
                if (Verify(midpoint.Midpoint(first), probes) is {} left) return left;
                if (Verify(probes.FindTrial(1), null) is {} firstBalance) return firstBalance;
                if (Verify(midpoint.Midpoint(second), probes) is {} right) return right;
                return Verify(probes.FindTrial(1), null) ?? VerifyNearEndpoint(first, second) ?? VerifyNearEndpoint(second, first);
            }

            (DemandSolution, RegenerationRuns)? VerifyNearEndpoint(RegenerationRuns endpoint, RegenerationRuns opposite)
            {
                if (!endpoint.SameRecipesAs(opposite)) return null;
                // 端点から工程を一つずつ内側に動かし、在庫側の制約と工程間の依存を測る
                // Move one run at a time just inside the endpoint to sample stock limits and dependencies between runs.
                var probes = new RegenerationFixedPoint();
                if (Verify(endpoint, probes) is {} confirmed) return confirmed;
                var steps = MaterialRunRatio.FromDouble(EndpointProbeDivisor);
                for (var i = 0; i < endpoint.Runs.Count; i++)
                {
                    var run = endpoint.Runs[i];
                    var delta = opposite.Runs[i].Runs - run.Runs;
                    if (delta.Sign == 0) continue;
                    var sample = endpoint.Runs.ToArray();
                    sample[i] = run.WithRuns(run.Runs + delta / steps);
                    if (Verify(new RegenerationRuns(sample), probes) is {} nearby) return nearby;
                }
                return Verify(probes.FindTrial(1), null);
            }

            (DemandSolution, RegenerationRuns)? Verify(RegenerationRuns trial, RegenerationFixedPoint probes)
            {
                if (trial == null) return null;
                var demand = DemandSolver.Solve(targets, table, trial.Flows, solution.Materials);
                if (demand.Status != DemandSolveStatus.Converged) return null;
                var allocation = RegenerationAssignment.Assign(catalog, table, demand, trial);
                if (probes != null && trial.SameRecipesAs(allocation)) probes.Add(trial, allocation);
                return allocation.SameAs(trial) ? (demand, allocation) : null;
            }

            #endregion
        }
    }
}
