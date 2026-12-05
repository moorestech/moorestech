using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.Block.Blocks.Machine.Module;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程に挿したモジュールの倍率（処理時間・電力・追加出力）
    /// Multipliers from the modules placed in a process (time, power, extra output)
    /// </summary>
    public readonly struct ProcessModifiers
    {
        internal static readonly ProcessModifiers None = new(1d, 1d, 0d);

        internal double TimeMultiplier { get; }
        internal double PowerMultiplier { get; }
        private double ExtraOutputChance { get; }

        private ProcessModifiers(double timeMultiplier, double powerMultiplier, double extraOutputChance)
        {
            TimeMultiplier = timeMultiplier;
            PowerMultiplier = powerMultiplier;
            ExtraOutputChance = extraOutputChance;
        }

        // 追加出力はアイテムだけに効く（液体の出力は増えない）
        // Extra output applies to items only (fluid outputs do not grow)
        internal double YieldOf(MaterialKey material) => material.Kind == MaterialKind.Item ? 1d + ExtraOutputChance : 1d;

        internal static ProcessModifiers From(ProductionCatalog catalog, ProductionMachine machine, IReadOnlyList<System.Guid> moduleItemGuids)
        {
            // 1 スロットにスタック上限まで挿した前提。枠を超える分は数えず、空でないモジュールを捨てたときだけログへ（自動の機械が替わったときに起きる）
            // Assume full stacks per slot; entries beyond the slots are ignored, logged only when a real module is dropped (happens when auto switches machines)
            for (var i = machine.ModuleSlotCount; i < moduleItemGuids.Count; i++)
            {
                if (moduleItemGuids[i] == System.Guid.Empty) continue;
                Debug.LogWarning($"[ProcessModifiers] module {moduleItemGuids[i]} in slot {i} is beyond the {machine.ModuleSlotCount} slots of machine {machine.BlockGuid}; ignored in the calculation");
            }
            var equipped = new List<MachineModuleEffect.EquippedModule>();
            for (var i = 0; i < moduleItemGuids.Count && i < machine.ModuleSlotCount; i++)
            {
                // 空の枠（Guid.Empty）は飛ばす。保存の形は枠の数だけの Guid の列
                // Skip empty slots (Guid.Empty); the saved form is one Guid per slot
                if (moduleItemGuids[i] == System.Guid.Empty) continue;
                if (!catalog.TryGetModule(moduleItemGuids[i], out var module))
                {
                    Debug.LogWarning($"[ProcessModifiers] module {moduleItemGuids[i]} is not unlocked; ignored in the calculation");
                    continue;
                }
                // 品質を受けない機械の品質モジュールはゲームでも効かない（規則は ProductionModule.WorksOn の 1 か所）
                // A quality module on a machine that refuses it has no effect in the game either (rule lives in ProductionModule.WorksOn)
                if (!module.WorksOn(machine.AllowQualityModule))
                {
                    Debug.LogWarning($"[ProcessModifiers] quality module {module.ItemGuid} is not accepted by machine {machine.BlockGuid}; ignored in the calculation");
                    continue;
                }
                equipped.Add(new MachineModuleEffect.EquippedModule(module.Master, System.Math.Min(module.ItemStackLimit, catalog.ModuleStackLimit)));
            }
            if (equipped.Count == 0) return None;
            var effect = MachineModuleEffect.Aggregate(equipped);
            return new ProcessModifiers(effect.ProcessingTimeMultiplier, effect.PowerMultiplier, effect.ExtraOutputChance);
        }
    }
}
