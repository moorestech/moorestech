using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 原料表の行（採掘・液体源・供給・未解放の素材）
    /// Raw-material rows (mined, pumped, supplied or locked materials)
    /// </summary>
    public static class RawMaterialRowsBuilder
    {
        public static IReadOnlyList<RawMaterialRow> Build(ProductionPlanResult result)
        {
            // 副産物を充当した後の不足分を外部調達量として示す
            // Show the net quantity still needed after by-products have been allocated
            return result.Processes
                .Where(p => p.Process is SourceProcess || p.Process is SuppliedProcess || p.Process is LockedProcess)
                .Where(p => 0d < p.ProducedPerMinute)
                .Select(p => new RawMaterialRow(p))
                .ToList();
        }
    }
}
