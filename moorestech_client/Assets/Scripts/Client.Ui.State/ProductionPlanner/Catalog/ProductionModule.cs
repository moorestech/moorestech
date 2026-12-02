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
        public Guid ItemGuid { get; }
        public ItemId ItemId { get; }
        public ModuleMasterElement Master { get; }

        public ProductionModule(Guid itemGuid, ItemId itemId, ModuleMasterElement master)
        {
            ItemGuid = itemGuid;
            ItemId = itemId;
            Master = master;
        }

        // 品質を受けない機械では品質モジュールは効かない（ゲームの VanillaMachineModuleInventory.IsModuleEffective と同じ規則）
        // A quality module has no effect on a machine that refuses quality (same rule as the game's VanillaMachineModuleInventory.IsModuleEffective)
        public bool WorksOn(bool machineAllowsQualityModule) => machineAllowsQualityModule || Master.EffectAxis != ModuleMasterElement.EffectAxisConst.Quality;
    }
}
