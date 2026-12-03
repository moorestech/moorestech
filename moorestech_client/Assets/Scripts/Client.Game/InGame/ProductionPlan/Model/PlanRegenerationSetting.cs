using System;
using System.Collections.Generic;
using System.Linq;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 機械と作り方は再生レシピで決まる
    /// The recycling recipe fixes the machine and route.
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
