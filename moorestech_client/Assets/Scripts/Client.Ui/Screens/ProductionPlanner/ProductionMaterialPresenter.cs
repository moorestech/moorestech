using System;
using Client.Localization;
using Client.Ui.Content;
using Client.Ui.Foundation.Icons;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Core.Master;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画の素材と機械の画像・名前を表示素材へ引く
    /// Resolves planner materials and machines into icons and names
    /// </summary>
    public sealed class ProductionMaterialPresenter
    {
        private readonly GameContentPresentation _content;

        public ProductionMaterialPresenter(GameContentPresentation content)
        {
            _content = content;
        }

        internal bool TryIcon(MaterialRef material, out UiIcon icon)
        {
            icon = material switch
            {
                ItemMaterialRef item => _content.Item(item.ItemId),
                FluidMaterialRef fluid => _content.Fluid(fluid.FluidId),
                _ => null,
            };
            return icon != null;
        }

        internal UiText Name(MaterialRef material)
        {
            return material switch
            {
                ItemMaterialRef item => _content.ItemName(item.ItemId),
                FluidMaterialRef fluid => UiText.FromContent(ContentLocalizationKeys.FluidName(MasterHolder.FluidMaster.GetFluidGuid(fluid.FluidId))),
                UnresolvedMaterialRef unresolved => new UiText(LocalizationKeys.Ui.ProductionPlanner.UnresolvedMaterial, new[] { new LocalizationTextParam("id", unresolved.Material.Guid.ToString().Substring(0, 8)) }),
                _ => UiText.Empty,
            };
        }

        internal UiIcon MachineIcon(ProductionMachine machine) => _content.Block(machine.BlockId);

        internal UiText MachineName(ProductionMachine machine) => BlockName(machine.BlockGuid);

        internal bool TryBlockIcon(Guid blockGuid, out UiIcon icon)
        {
            var id = MasterHolder.BlockMaster.GetBlockIdOrNull(blockGuid);
            icon = id.HasValue ? _content.Block(id.Value) : null;
            return icon != null;
        }

        internal UiText BlockName(Guid blockGuid) => UiText.FromContent(ContentLocalizationKeys.BlockName(blockGuid));

        internal UiIcon ItemIcon(ItemId itemId) => _content.Item(itemId);
    }
}
