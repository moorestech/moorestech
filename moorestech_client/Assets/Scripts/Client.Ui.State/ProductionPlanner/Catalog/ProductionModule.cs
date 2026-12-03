using System;
using Core.Master;
using Mooresmaster.Model.ItemsModule;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 解放済みのモジュール1種
    /// One unlocked module kind
    /// </summary>
    public sealed class ProductionModule
    {
        public Guid ItemGuid => Master.ItemGuid;
        public ItemId ItemId { get; }
        internal int ItemStackLimit { get; }
        internal ModuleMasterElement Master { get; }

        public ProductionModule(ItemId itemId, ModuleMasterElement master, int itemStackLimit)
        {
            ItemId = itemId;
            Master = master;
            ItemStackLimit = itemStackLimit;
        }

        // 品質を受けない機械では品質モジュールは効かない（ゲームの VanillaMachineModuleInventory.IsModuleEffective と同じ規則）
        // A quality module has no effect on a machine that refuses quality (same rule as the game's VanillaMachineModuleInventory.IsModuleEffective)
        public bool WorksOn(bool machineAllowsQualityModule) => global::Game.Block.Blocks.Machine.Inventory.VanillaMachineModuleInventory.IsModuleEffective(Master, machineAllowsQualityModule);
    }
}
