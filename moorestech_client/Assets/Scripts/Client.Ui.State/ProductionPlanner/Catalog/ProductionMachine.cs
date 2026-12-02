using System;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 計画で使える機械1種（加工機・採掘機・ポンプ）
    /// One machine kind usable in plans (processor, miner or pump)
    /// </summary>
    public sealed class ProductionMachine
    {
        public Guid BlockGuid { get; }
        public BlockId BlockId { get; }
        internal int SortPriority { get; }
        public MachinePowerSpec Power { get; }
        public int ModuleSlotCount { get; }
        // 品質モジュールを受けるか（ゲームの機械と同じく、受けない機械では品質モジュールは効かない）
        // Whether quality modules are accepted (as in the game, they have no effect on other machines)
        public bool AllowQualityModule { get; }

        public ProductionMachine(Guid blockGuid, BlockId blockId, int sortPriority, MachinePowerSpec power, int moduleSlotCount, bool allowQualityModule)
        {
            BlockGuid = blockGuid;
            BlockId = blockId;
            SortPriority = sortPriority;
            Power = power;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
        }
    }
}
