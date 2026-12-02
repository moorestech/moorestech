using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public enum DemandSolveStatus
    {
        Converged,
        NotConverged,
    }

    /// <summary>
    /// 需要の解。RunRate はレシピなら毎分の加工回数、それ以外は毎分量
    /// Demand solution; RunRate is crafts per minute for recipes, amount per minute otherwise
    /// </summary>
    public sealed class DemandSolution
    {
        public DemandSolveStatus Status { get; }
        public IReadOnlyDictionary<MaterialKey, double> RunRate { get; }
        internal IReadOnlyDictionary<MaterialKey, double> MachineCounts { get; }
        public IReadOnlyDictionary<MaterialKey, double> GrossDemand { get; }
        public IReadOnlyDictionary<MaterialKey, double> ByproductCredit { get; }
        public IReadOnlyList<MaterialKey> Materials { get; }

        internal DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> machineCounts, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials)
        {
            Status = status;
            RunRate = runRate;
            MachineCounts = machineCounts;
            GrossDemand = grossDemand;
            ByproductCredit = byproductCredit;
            Materials = materials;
        }
    }
}
