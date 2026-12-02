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

        public ProcessTable(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            _catalog = catalog;
            _plan = plan;
        }

        public ResolvedProcess Get(MaterialKey material)
        {
            if (_processes.TryGetValue(material, out var cached)) return cached;
            var process = ProcessResolver.Resolve(_catalog, _plan.GetProcessSetting(material));
            _processes[material] = process;
            return process;
        }

        public ProcessModifiers ModifiersOf(MaterialKey material)
        {
            if (_modifiers.TryGetValue(material, out var cached)) return cached;
            var modifiers = Get(material) is RecipeProcess recipe ? ProcessModifiers.From(_catalog, recipe.Recipe.Machine, _plan.GetProcessSetting(material).ModuleItemGuids) : ProcessModifiers.None;
            _modifiers[material] = modifiers;
            return modifiers;
        }

        public bool TryGetBelt(out ProductionBelt belt, out bool isAuto)
        {
            // 固定したベルトが解放から外れていたら既定へ戻し、そのことをログに出す
            // If the fixed belt is no longer unlocked, fall back to the default and log it
            isAuto = _plan.Belt is AutoBeltChoice;
            if (_plan.Belt is FixedBeltChoice fixedBelt)
            {
                if (_catalog.TryGetBelt(fixedBelt.BlockGuid, out belt)) return true;
                Debug.LogWarning($"[ProcessTable] fixed belt {fixedBelt.BlockGuid} is not unlocked; counting with the default belt");
                isAuto = true;
            }
            return _catalog.TryGetDefaultBelt(out belt);
        }
    }
}
