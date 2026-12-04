using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 合算一覧の行（素材ごとに 1 行。目標が先）
    /// Rows of the merged list (one per material, targets first)
    /// </summary>
    public static class MergedListRowsBuilder
    {
        public static IReadOnlyList<MergedListRow> Build(ProductionPlanResult result)
        {
            // OrderBy は安定ソートなので、目標の中・目標以外の中は計算の順を保つ
            // OrderBy is stable, so the calculation order is kept within targets and non-targets
            var byproducts = new ProductionByproductFlow(result);
            return result.Processes.OrderBy(p => p.IsTarget ? 0 : 1)
                .Select(process =>
                {
                    var supply = byproducts.Summarize(process);
                    return new MergedListRow(process, supply.ReceivedByproduct, supply.Available);
                }).ToList();
        }

        public static double TotalMachines(IReadOnlyList<MergedListRow> rows) => rows.Sum(r => r.Process.MachineCountCeiling);
    }
}
