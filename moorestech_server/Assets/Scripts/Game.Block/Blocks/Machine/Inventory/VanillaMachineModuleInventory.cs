using System.Collections.Generic;
using Core.Inventory;
using Core.Item.Interface;
using Core.Master;
using Game.Block.Event;
using Game.Block.Interface;
using Game.Block.Interface.Event;
using Game.Block.Interface.MachineUpgrade;
using Game.Context;
using Mooresmaster.Model.ItemsModule;

namespace Game.Block.Blocks.Machine.Inventory
{
    /// <summary>
    ///     機械のモジュールスロット（統合スロットの第3レンジ）
    ///     The machine's module slots (third range in unified numbering)
    /// </summary>
    public class VanillaMachineModuleInventory : IVanillaMachineSubInventory
    {
        public IReadOnlyList<IItemStack> ModuleSlot => _itemDataStoreService.InventoryItems;
        IReadOnlyList<IItemStack> IVanillaMachineSubInventory.Items => ModuleSlot;

        private readonly OpenableInventoryItemDataStoreService _itemDataStoreService;
        private readonly bool _allowQualityModule;
        private readonly IModuleSlotStackLimitLookup _stackLimitLookup;

        public VanillaMachineModuleInventory(
            int moduleSlotCount,
            bool allowQualityModule,
            IModuleSlotStackLimitLookup stackLimitLookup,
            BlockOpenableInventoryUpdateEvent blockInventoryUpdate,
            BlockInstanceId blockInstanceId,
            int inputSlotSize,
            int outputSlotSize)
        {
            _allowQualityModule = allowQualityModule;
            _stackLimitLookup = stackLimitLookup;
            _itemDataStoreService = new OpenableInventoryItemDataStoreService(InvokeEvent, ServerContext.ItemStackFactory, moduleSlotCount);

            #region Internal

            void InvokeEvent(int slot, IItemStack itemStack)
            {
                // 第3レンジのためオフセットを加算して通知
                // Offset by the first two ranges when notifying
                blockInventoryUpdate.OnInventoryUpdateInvoke(new BlockOpenableInventoryUpdateEventProperties(
                    blockInstanceId, slot + inputSlotSize + outputSlotSize, itemStack));
            }

            #endregion
        }

        public void SetItem(int slot, IItemStack itemStack)
        {
            _itemDataStoreService.SetItem(slot, itemStack);
        }

        // 不許可の品質モジュールと、上限を超える入れ替えだけを拒否する。非モジュールは従来どおり置ける（効果集計が無視する）
        // Refuse only a disallowed quality module and a swap above the limit; non-module items stay placeable as before (the aggregation ignores them)
        public MachineSlotPlacementCheck CheckPlacement(int localSlot, IItemStack itemStack)
        {
            if (itemStack.Id == ItemMaster.EmptyItemId) return MachineSlotPlacementCheck.Allowed;

            // 別アイテムとの入れ替えは丸ごと置くので上限超えを拒否する。空き・同じIDへは ReplaceItem が上限で切る
            // A swap with a different item writes the whole stack, so refuse it above the limit; ReplaceItem clips empty or same-ID targets
            var isSwap = MachineSubInventoryReplaceUtil.IsSwap(ModuleSlot[localSlot], itemStack);
            if (isSwap && GetSlotStackLimit() < itemStack.Count) return MachineSlotPlacementCheck.ExceedsModuleSlotStackLimit;

            var module = MasterHolder.ItemMaster.GetModuleByItemIdOrNull(itemStack.Id);
            if (module == null) return MachineSlotPlacementCheck.Allowed;
            return IsModuleEffective(module) ? MachineSlotPlacementCheck.Allowed : MachineSlotPlacementCheck.ModuleNotAllowedOnMachine;
        }

        // 研究で上がる全機械共通の上限
        // The limit shared by every machine, raised by research
        public int GetSlotStackLimit() => _stackLimitLookup.CurrentStackLimit;

        // この機械で効くモジュールか。品質は許可された機械だけで効く
        // Whether the module works on this machine; quality works only where allowed
        public bool IsModuleEffective(ModuleMasterElement module)
        {
            return IsModuleEffective(module, _allowQualityModule);
        }

        public static bool IsModuleEffective(ModuleMasterElement module, bool allowsQuality) => allowsQuality || module.EffectAxis != ModuleMasterElement.EffectAxisConst.Quality;

        // そのモジュールをあと1個、効く形で入れられるか
        // Whether one more of the module fits effectively
        public bool CanAcceptOneMore(ModuleMasterElement module)
        {
            if (!IsModuleEffective(module)) return false;
            var incoming = ServerContext.ItemStackFactory.Create(module.ItemGuid, 1);
            foreach (var stack in ModuleSlot)
            {
                // 実挿入と同じ加算でアイテム上限・属性も照合し、装着枠には書き戻さない
                // Preview the insertion addition with its item limit and metadata without writing to the slot
                if (stack.Count >= GetSlotStackLimit() || MachineSubInventoryReplaceUtil.IsSwap(stack, incoming)) continue;
                if (stack.AddItem(incoming).RemainderItemStack.Count == 0) return true;
            }
            return false;
        }

        public void SetItemWithoutEvent(int slot, IItemStack itemStack)
        {
            _itemDataStoreService.SetItemWithoutEvent(slot, itemStack);
        }
    }
}
