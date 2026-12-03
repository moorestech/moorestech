using System.Collections.Generic;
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
            var runs = RegenerationRuns.None;
            var solution = DemandSolver.Solve(targets, table, runs.Flows);
            for (var round = 0; round < MaxRounds; round++)
            {
                // silent-ok: 未収束は DemandSolver がログ済み / 画面上部の未収束の帯
                if (solution.Status == DemandSolveStatus.NotConverged) return (solution, runs);
                var next = RegenerationAssignment.Assign(catalog, table, solution, runs);
                if (next.SameAs(runs)) return (solution, runs);
                runs = next;
                solution = DemandSolver.Solve(targets, table, runs.Flows, solution.Materials);
            }

            Debug.LogWarning($"[RegenerationBalance] regeneration assignment did not settle in {MaxRounds} rounds; showing the last one as not converged");
            return (solution.AsNotConverged(), runs);
        }
    }
}
