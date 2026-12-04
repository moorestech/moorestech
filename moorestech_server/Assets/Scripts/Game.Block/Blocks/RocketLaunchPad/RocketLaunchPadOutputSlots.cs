using System.Collections.Generic;
using Core.Inventory;
using Core.Master;
using Game.Block.Blocks.Connector;
using Core.Item.Interface;
using Game.Block.Blocks.Service;
using Game.Block.Interface.Component;
using Game.Orbit;
using Game.SpaceElevator;
using Game.Block.Interface.State;
using UnityEngine;

namespace Game.Block.Blocks.RocketLaunchPad
{
    // 出力口へ成果を入れ、中身を接続先へ流す。入りきるかは機械の出力と同じく書き込まずに試す
    // Stores outputs into the output slots and pushes them onward; the fit check simulates without writing, like machine outputs
    internal class RocketLaunchPadOutputSlots
    {
        private readonly RocketLaunchPadSlotLayout _layout;
        private readonly OpenableInventoryItemDataStoreService _slots;
        private readonly IBlockInventoryInserter _beltOutput;
        private readonly SpaceElevatorCablePool _cablePool;
        private readonly IOrbitalArrivalService _arrivalService;
        private bool _waitingForCableCapacity;

        public RocketLaunchPadOutputSlots(RocketLaunchPadSlotLayout layout, OpenableInventoryItemDataStoreService slots, IBlockInventoryInserter beltOutput, SpaceElevatorCablePool cablePool, IOrbitalArrivalService arrivalService)
        {
            _layout = layout;
            _slots = slots;
            _beltOutput = beltOutput;
            _cablePool = cablePool;
            _arrivalService = arrivalService;
        }

        public bool CanAcceptArrival(ItemId itemId, int count)
        {
            return _cablePool.CanAcceptArrival(itemId, count) && TrySimulate(_arrivalService.PreviewArrivalOutputs(itemId, count), out _);
        }

        public bool TryConfirmArrivalFits(ItemId itemId, int count, out RocketLaunchPadWaitReason denyReason)
        {
            // 打ち上げ直前の確認。書き込まず、到着時と同じ規則で入りきるかだけを見る
            // Pre-launch check: write nothing and test the fit with the same rules as arrival
            var fits = CableFits(itemId, count) && TrySimulate(_arrivalService.PreviewArrivalOutputs(itemId, count), out _);
            denyReason = fits ? RocketLaunchPadWaitReason.None : RocketLaunchPadWaitReason.OutputFull;
            return fits;
        }

        public bool TryCompleteArrival(ItemId itemId, int count, out RocketLaunchPadWaitReason denyReason)
        {
            // プール不足は積荷を保持して待つ
            // Keep cargo and wait when the cable pool cannot accept the entire arrival
            if (!CableFits(itemId, count))
            {
                denyReason = RocketLaunchPadWaitReason.OutputFull;
                return false;
            }

            // 到着受理後に模擬配置を確定
            // Determine placement before notification and commit that placement after acceptance
            if (!TrySimulate(_arrivalService.PreviewArrivalOutputs(itemId, count), out var simulated))
            {
                denyReason = RocketLaunchPadWaitReason.OutputFull;
                return false; // silent-ok: 出口待ちは通常の待機 / 呼出側がUIの待ち理由へ反映する
            }
            _arrivalService.Arrive(itemId, count);
            for (var i = 0; i < _layout.OutputSlots.Count; i++)
            {
                var current = _slots.GetItem(_layout.OutputSlots[i]);
                // silent-ok: 不変スロットの通知を抑える / 同じ在庫値は既にUIへ通知済み
                if (simulated[i].Id == current.Id && simulated[i].Count == current.Count) continue;
                _slots.SetItem(_layout.OutputSlots[i], simulated[i]);
            }
            denyReason = RocketLaunchPadWaitReason.None;
            return true;
        }

        private bool CableFits(ItemId itemId, int count)
        {
            // ケーブルプールの容量不足は待機の始まりで1回だけ警告する
            // Warn once at the start of a wait caused by cable pool capacity
            if (_cablePool.CanAcceptArrival(itemId, count))
            {
                _waitingForCableCapacity = false;
                return true;
            }
            if (!_waitingForCableCapacity) Debug.LogWarning($"ケーブルプールの容量不足で到着を待機します amount:{_cablePool.Amount} count:{count}");
            _waitingForCableCapacity = true;
            return false;
        }

        private bool TrySimulate(IReadOnlyList<IItemStack> outputs, out List<IItemStack> simulated)
        {
            // 建造前と到着直前に同じ配置規則を使う
            // Use the same placement rules before construction and arrival
            simulated = CopyOutputSlots();
            return InventoryInsertItem.TryFillAllPreferringExisting(outputs, simulated);

            #region Internal
            List<IItemStack> CopyOutputSlots()
            {
                var copy = new List<IItemStack>();
                foreach (var slot in _layout.OutputSlots) copy.Add(_slots.GetItem(slot));
                return copy;
            }

            #endregion
        }

        public void PushToConnected()
        {
            // 機械と同じく毎tick接続先へ搬出
            // Push output contents to connected inventories each tick, like machines
            BlockOutputTransfer.Transfer(_slots, _layout.OutputSlots, _beltOutput);
        }

    }
}
