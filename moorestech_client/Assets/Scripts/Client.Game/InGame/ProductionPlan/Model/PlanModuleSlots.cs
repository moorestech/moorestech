using System;
using System.Collections.Generic;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public static class PlanModuleSlots
    {
        // 保存した列に無い枠は空のまま使う
        // Treat slots omitted from the saved list as empty.
        public static Guid GetOrEmpty(IReadOnlyList<Guid> modules, int slotIndex) =>
            slotIndex < modules.Count ? modules[slotIndex] : Guid.Empty;
    }
}
