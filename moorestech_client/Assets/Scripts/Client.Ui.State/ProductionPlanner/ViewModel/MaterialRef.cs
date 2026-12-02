using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 表示用の素材の参照（アイテム・液体・マスタで引けない Guid）
    /// Display reference to a material (item, fluid, or a Guid the master cannot resolve)
    /// </summary>
    public abstract class MaterialRef
    {
    }

    public sealed class ItemMaterialRef : MaterialRef
    {
        public ItemId ItemId { get; }
        internal ItemMaterialRef(ItemId itemId) { ItemId = itemId; }
    }

    public sealed class FluidMaterialRef : MaterialRef
    {
        public FluidId FluidId { get; }
        internal FluidMaterialRef(FluidId fluidId) { FluidId = fluidId; }
    }

    public sealed class UnresolvedMaterialRef : MaterialRef
    {
        public MaterialKey Material { get; }
        internal UnresolvedMaterialRef(MaterialKey material) { Material = material; }
    }

    public static class MaterialRefResolver
    {
        public static MaterialRef Resolve(MaterialKey material)
        {
            // マスタから消えた素材は計画に残したまま「解決できない」と出し、開発者向けにも残す
            // A material removed from the master stays in the plan, shown as unresolved and logged for developers
            if (material.Kind == MaterialKind.Item && MasterHolder.ItemMaster.GetItemIdOrNull(material.Guid) is { } itemId) return new ItemMaterialRef(itemId);
            if (material.Kind == MaterialKind.Fluid && MasterHolder.FluidMaster.GetFluidIdOrNull(material.Guid) is { } fluidId) return new FluidMaterialRef(fluidId);
            UnityEngine.Debug.LogWarning($"[ProductionPlanner] material {material} is not in the master; shown as unresolved");
            return new UnresolvedMaterialRef(material);
        }
    }
}
