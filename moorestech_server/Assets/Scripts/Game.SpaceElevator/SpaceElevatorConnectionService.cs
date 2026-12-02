using System.Collections.Generic;
using System.Linq;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;

namespace Game.SpaceElevator
{
    /// <summary>
    ///     拠点の接続・撤去時の返却・残量と次の1基の本数と接続できるかの配信を受け持つ。次の1基の本数は接続済みの数で倍々に増える（ADR 0110）
    ///     Owns connecting, the refund on removal and pushing the pool amount, next base's cost and connectability; the cost doubles per connected base (ADR 0110)
    /// </summary>
    public class SpaceElevatorConnectionService : IBootInitializable
    {
        private readonly SpaceElevatorCablePool _pool;
        private readonly Dictionary<BlockInstanceId, TrackedSpaceElevatorBase> _bases = new();

        public SpaceElevatorConnectionService(SpaceElevatorCablePool pool)
        {
            _pool = pool;
        }

        public void Load()
        {
            // ワールドロードより前に購読し、ロードで置かれる拠点も拾う
            // Subscribe before the world loads so bases placed by the load are tracked too
            ServerContext.WorldBlockUpdateEvent.OnBlockPlaceEvent.Subscribe(properties => OnBlockPlaced(properties.BlockData.Block));
            ServerContext.WorldBlockUpdateEvent.OnBlockRemoveEvent.Subscribe(properties => OnBlockRemoved(properties.BlockData.Block));
            _pool.OnAmountChanged.Subscribe(_ => PushAvailabilityToAll());
            #region Internal
            void OnBlockPlaced(IBlock block)
            {
                if (!block.ComponentManager.TryGetComponent<ISpaceElevatorBase>(out var elevatorBase)) return;
                var param = (SpaceElevatorBaseBlockParam)block.BlockMasterElement.BlockParam;
                var cost = new SpaceElevatorCableCost(param.FirstElevatorCableCount, param.CableCountMultiplierPerConnectedElevator);
                var cargoSelector = block.GetComponent<IOrbitalCargoSelectorComponent>();
                _bases[block.BlockInstanceId] = new TrackedSpaceElevatorBase(elevatorBase, cargoSelector, cost);
                // ロードで接続済みの拠点が置かれると他の拠点の次の本数も変わるので全拠点へ配る
                // A connected base placed by a load changes every base's next cost, so push to all
                PushAvailabilityToAll();
            }
            void OnBlockRemoved(IBlock block)
            {
                if (!_bases.TryGetValue(block.BlockInstanceId, out var tracked)) return;

                // 接続済みの拠点だけが最後の1基分をプールへ戻す。撤去イベントはDestroyより前に来るので状態を読める
                // Only a connected base returns the last base's cost; the remove event fires before Destroy, so its state is still readable
                if (tracked.Base.IsConnected) _pool.Add(RefundOf(tracked));
                // 返却の失敗は撤去を止めるため、再試行に必要な追跡は成功後に外す
                // A failed refund aborts removal, so retain tracking for a retry until the refund succeeds
                _bases.Remove(block.BlockInstanceId);
                PushAvailabilityToAll();
            }
            #endregion
        }

        // segmentを消す前に、撤去で戻る全ケーブルの受け入れを確認する
        // Check the full cable refund before removal discards any segment items
        public bool CanRemove(IBlock block)
        {
            if (!_bases.TryGetValue(block.BlockInstanceId, out var tracked) || !tracked.Base.IsConnected) return true;
            var refund = RefundOf(tracked);
            if (refund <= int.MaxValue - _pool.Amount) return true;
            Debug.LogWarning($"[SpaceElevator] removal denied: cable pool overflow instance={block.BlockInstanceId} amount={_pool.Amount} refund={refund}");
            return false;
        }

        public SpaceElevatorConnectResult Connect(IBlock block)
        {
            if (!_bases.TryGetValue(block.BlockInstanceId, out var tracked)) return Refuse(SpaceElevatorConnectResult.NotSpaceElevatorBase, "");
            if (tracked.Base.IsConnected) return Refuse(SpaceElevatorConnectResult.AlreadyConnected, "");
            // 積荷を選ぶまで接続させず、ケーブル消費より先に拒否する（ADR 0106 7）
            // Refuse until a cargo is selected, before consuming cables (ADR 0106 7)
            if (tracked.CargoSelector.Selection is UnselectedOrbitalCargo) return Refuse(SpaceElevatorConnectResult.CargoNotSelected, "");

            // 次の1基の本数を引いて接続し、接続数が増えた後の本数を全拠点へ配る
            // Take the next base's cost, connect, then push the cost for the new connected count to all bases
            var required = RequiredForNext(tracked);
            if (!_pool.TryTake(required)) return Refuse(SpaceElevatorConnectResult.InsufficientCable, $" pool={_pool.Amount} required={required}");
            tracked.Base.MarkConnected();
            PushAvailabilityToAll();
            return SpaceElevatorConnectResult.Connected;

            #region Internal

            SpaceElevatorConnectResult Refuse(SpaceElevatorConnectResult reason, string detail)
            {
                // 操作の拒否を対象とともに記録する
                // Record a rejected operation together with its target
                Debug.Log($"[SpaceElevator] connection denied: {reason} instance={block.BlockInstanceId.AsPrimitive()} position={block.BlockPositionInfo.OriginalPos}{detail}");
                return reason;
            }

            #endregion
        }

        // 接続できるかはプールの HasEnough で決め、拠点へは結果だけを渡す
        // Connectability is decided by the pool's HasEnough; the base only receives the result
        private void PushAvailabilityToAll()
        {
            foreach (var tracked in _bases.Values)
            {
                var required = RequiredForNext(tracked);
                tracked.Base.SetCablePoolAvailability(new SpaceElevatorCableAvailability(_pool.Amount, required, _pool.HasEnough(required)));
            }
        }

        private long RequiredForNext(TrackedSpaceElevatorBase tracked)
        {
            return tracked.Cost.ForConnectedCount(ConnectedCount());
        }

        // 撤去で戻すのは撤去後の接続数で計算した本数（最後の1基分）。撤去と付け直しで得も損もしない
        // The refund is the cost at the post-removal connected count (the last base's cost), so remove-and-reconnect is neutral
        private long RefundOf(TrackedSpaceElevatorBase tracked)
        {
            return tracked.Cost.ForConnectedCount(ConnectedCount() - 1);
        }

        private int ConnectedCount()
        {
            return _bases.Values.Count(tracked => tracked.Base.IsConnected);
        }

        // 追跡中の拠点と、次の1基の本数の計算
        // A tracked base and its cable cost calculation
        private class TrackedSpaceElevatorBase
        {
            public readonly ISpaceElevatorBase Base;
            public readonly IOrbitalCargoSelectorComponent CargoSelector;
            public readonly SpaceElevatorCableCost Cost;

            public TrackedSpaceElevatorBase(ISpaceElevatorBase elevatorBase, IOrbitalCargoSelectorComponent cargoSelector, SpaceElevatorCableCost cost)
            {
                Base = elevatorBase;
                CargoSelector = cargoSelector;
                Cost = cost;
            }
        }
    }
}
