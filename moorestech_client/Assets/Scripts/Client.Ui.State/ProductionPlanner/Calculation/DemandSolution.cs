using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Catalog;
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
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactRates { get; }
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactDemand { get; }
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactCredit { get; }
        public IReadOnlyDictionary<MaterialKey, double> GrossDemand { get; }
        public IReadOnlyDictionary<MaterialKey, double> ByproductCredit { get; }
        public IReadOnlyList<MaterialKey> Materials { get; }

        internal DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> machineCounts, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials)
            : this(status, runRate, machineCounts, grossDemand, byproductCredit, materials, new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>())
        {
        }

        internal DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> machineCounts, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials,
            IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactRates, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactDemand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactCredit)
        {
            Status = status;
            RunRate = runRate;
            MachineCounts = machineCounts;
            ExactRates = exactRates;
            ExactDemand = exactDemand;
            ExactCredit = exactCredit;
            GrossDemand = grossDemand;
            ByproductCredit = byproductCredit;
            Materials = materials;
        }

        // 同じレシピのどの出力が実際に設備を動かすかは、計算で決まった稼働量を使う
        // The solved run rates identify the output that operates each shared recipe.
        internal IReadOnlyDictionary<ProductionRecipe, MaterialKey> RecipeOwners(ProcessTable table)
            => RunRate.Keys.Where(key => table.Get(key) is RecipeProcess)
                .ToDictionary(key => ((RecipeProcess)table.Get(key)).Recipe, key => key);

        // 再生の割当が収まらなかったとき、最後の解を未収束として出す
        // Show the last solution as not converged when the regeneration assignment did not settle
        internal DemandSolution AsNotConverged() => new(DemandSolveStatus.NotConverged, RunRate, MachineCounts, GrossDemand, ByproductCredit, Materials, ExactRates, ExactDemand, ExactCredit);
    }
}
