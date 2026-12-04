using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 1 回の計算の中で、素材ごとの工程とモジュール倍率を引く表
    /// Per-calculation table of each material's process and module multipliers
    /// </summary>
    public sealed class ProcessTable
    {
        private readonly ProductionCatalog _catalog;
        private readonly ProductionPlanSnapshot _plan;
        private readonly Dictionary<MaterialKey, ResolvedProcess> _processes = new();
        private readonly Dictionary<MaterialKey, ProcessModifiers> _modifiers = new();
        private readonly Dictionary<RegenerationProcessKey, ProcessModifiers> _regenerationModifiers = new();

        public ProcessTable(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            _catalog = catalog;
            _plan = plan;
        }

        internal ResolvedProcess Get(MaterialKey material)
        {
            if (_processes.TryGetValue(material, out var cached)) return cached;
            var process = ProcessResolver.Resolve(_catalog, _plan.GetStandardProcessSetting(material));
            _processes[material] = process;
            return process;
        }

        internal ProcessModifiers ModifiersOf(MaterialKey material)
        {
            if (_modifiers.TryGetValue(material, out var cached)) return cached;
            var modifiers = Get(material) is RecipeProcess recipe ? ProcessModifiers.From(_catalog, recipe.Recipe.Machine, _plan.GetStandardProcessSetting(material).ModuleItemGuids) : ProcessModifiers.None;
            _modifiers[material] = modifiers;
            return modifiers;
        }

        // 作り方が「自動」か（再生は自動の素材だけに入れる。裁定 2026-12-04）
        // Whether the route is automatic (regeneration only goes to automatic materials; ruling 2026-12-04)
        internal bool IsAutoChoice(MaterialKey material) => _plan.GetStandardProcessSetting(material).Machine is AutoMachineChoice;

        // 再生工程のモジュール倍率。機械は再生レシピの機械、モジュールは再生の設定から（割当の回ごとに引くのでログが重ならないよう覚える）
        // Module multipliers of a regeneration process: the recycling recipe's machine and the regeneration settings (cached so per-round lookups do not repeat logs)
        internal ProcessModifiers RegenerationModifiersOf(RegenerationProcessKey key, RecipeProcess process)
        {
            if (_regenerationModifiers.TryGetValue(key, out var cached)) return cached;
            var modifiers = ProcessModifiers.From(_catalog, process.Recipe.Machine, _plan.GetRegenerationSetting(key).ModuleItemGuids);
            _regenerationModifiers[key] = modifiers;
            return modifiers;
        }

        internal bool TryGetBelt(out ProductionBelt belt)
        {
            // 固定ベルト未解放時は警告し既定を使う
            // Warn and use the default if the fixed belt is locked.
            if (_plan.Belt is AutoBeltChoice) return _catalog.TryGetDefaultBelt(out belt);
            var fixedBelt = (FixedBeltChoice)_plan.Belt;
            if (_catalog.TryGetBelt(fixedBelt.BlockGuid, out belt)) return true;
            Debug.LogWarning($"[ProcessTable] fixed belt {fixedBelt.BlockGuid} is not unlocked; counting with the default belt");
            return _catalog.TryGetDefaultBelt(out belt);
        }
    }
}
