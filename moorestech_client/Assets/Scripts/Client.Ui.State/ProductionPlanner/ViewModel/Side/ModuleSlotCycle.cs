using System;
using System.Collections.Generic;
using Client.Ui.State.ProductionPlanner.Catalog;
using Mooresmaster.Model.ItemsModule;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// モジュールの枠を 1 つ送る（空→挿せるモジュールの順→空）
    /// Advances one module slot (empty → each insertable module → empty)
    /// </summary>
    public static class ModuleSlotCycle
    {
        public static IReadOnlyList<Guid> Next(IReadOnlyList<Guid> current, int slotIndex, int slotCount, bool allowQualityModule, IReadOnlyList<ProductionModule> modules)
        {
            // 枠の数に揃え、足りない枠は空。品質を受けない機械では品質モジュールを候補から外す（ゲームでも効かない）
            // Pad to the slot count; missing slots are empty. Machines refusing quality skip quality modules (they have no effect in game)
            var slots = new Guid[slotCount];

            var insertable = new List<ProductionModule>();
            foreach (var module in modules)
            {
                if (module.WorksOn(allowQualityModule)) insertable.Add(module);
            }

            var allowed = new HashSet<Guid>();
            foreach (var module in insertable) allowed.Add(module.ItemGuid);
            for (var i = 0; i < Math.Min(current.Count, slotCount); i++)
                if (allowed.Contains(current[i])) slots[i] = current[i];
            var index = insertable.FindIndex(m => m.ItemGuid == slots[slotIndex]);
            slots[slotIndex] = index + 1 < insertable.Count ? insertable[index + 1].ItemGuid : Guid.Empty;

            // 全部空に戻ったら既定（空の列）にして、工程の設定を計画から消せるようにする
            // When every slot is empty again, return the default (empty list) so the setting can drop out of the plan
            foreach (var slot in slots) if (slot != Guid.Empty) return slots;
            return Array.Empty<Guid>();
        }
    }
}
