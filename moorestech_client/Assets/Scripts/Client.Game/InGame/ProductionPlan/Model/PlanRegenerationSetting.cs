using System;
using System.Collections.Generic;
using System.Linq;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 再生工程の設定（モジュールだけ。機械と作り方は再生レシピで決まる）
    /// Settings of a regeneration process (modules only; the recycling recipe fixes machine and route)
    /// </summary>
    public sealed class PlanRegenerationSetting
    {
        public RegenerationProcessKey Key { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }

        public PlanRegenerationSetting(RegenerationProcessKey key, IReadOnlyList<Guid> moduleItemGuids)
        {
            Key = key;
            ModuleItemGuids = Array.AsReadOnly(moduleItemGuids.ToArray());
        }

        public static PlanRegenerationSetting Default(RegenerationProcessKey key) => new(key, Array.Empty<Guid>());

        // 空の枠だけなら既定（保存しない）
        // Only empty slots means default (not saved)
        public bool IsDefault => ModuleItemGuids.All(guid => guid == Guid.Empty);
    }
}
