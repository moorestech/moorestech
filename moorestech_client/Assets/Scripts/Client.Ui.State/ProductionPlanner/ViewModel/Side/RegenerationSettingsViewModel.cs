using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 再生工程の設定の VM（素材と再生レシピ・モジュールの枠だけ。作り方の候補と供給は持たない）
    /// VM for regeneration settings (material, recycling recipe and module slots only; no route candidates or supply)
    /// </summary>
    public sealed class RegenerationSettingsViewModel
    {
        public RegenerationProcessKey Key { get; }
        public int ModuleSlotCount { get; }
        public bool AllowQualityModule { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }

        internal RegenerationSettingsViewModel(RegenerationProcessKey key, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids)
        {
            Key = key;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
            ModuleItemGuids = moduleItemGuids;
        }
    }
}
