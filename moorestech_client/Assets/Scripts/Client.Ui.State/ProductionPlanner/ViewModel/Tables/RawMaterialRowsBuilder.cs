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
            // 未解放は作られないので、必要量（需要）を出す
            // Locked materials are never produced, so show the demand instead
            return result.Processes
                .Where(p => p.Process is SourceProcess || p.Process is SuppliedProcess || p.Process is LockedProcess)
                .Select(p => new RawMaterialRow(p.Process.Material, p, p.Process is LockedProcess ? p.DemandPerMinute : p.ProducedPerMinute))
                .ToList();
        }
    }
}
