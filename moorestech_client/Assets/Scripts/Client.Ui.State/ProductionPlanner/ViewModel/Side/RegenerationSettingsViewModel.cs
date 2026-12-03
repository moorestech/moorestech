using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 作り方と供給の選択肢を持たない
    /// Holds no route candidates or supply option.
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
