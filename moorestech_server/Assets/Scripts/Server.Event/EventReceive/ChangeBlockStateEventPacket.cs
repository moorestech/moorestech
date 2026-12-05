using System.Collections.Generic;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Game.Context;
using Game.PlayerInventory.Interface.Subscription;
using Game.World.Interface.DataStore;
using UniRx;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // tick内の状態通知を発生順に束ねる。全員向けは差分、画面用は通知ごとに全項目を載せる（ADR 0109）
    // Bundles state notices in tick order. Broadcasts carry diffs, while screen updates carry all screen items per notice (ADR 0109)
    public class ChangeBlockStateEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:blockStatesTickBundle";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly BlockStateChangeLedger _ledger = new();

        // 全員向けの差分と、振り分け前の全項目の受け皿を使い回す
        // Reuse the buffers for broadcast diffs and for all items before splitting
        private readonly List<KeyValuePair<string, byte[]>> _changedItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _allItems = new();

        // tick末尾の送信まで溜める状態変化。同じ座標の途中の状態も発生順に残す
        // State changes held until the tick-end broadcast; intermediate states of a position are kept in order
        private readonly List<(Vector3Int pos, byte[] payload)> _pendingStates = new();

        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;
        private readonly OpenScreenBlockStateQueue _openScreenQueue;
        private readonly List<KeyValuePair<string, byte[]>> _everyoneItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _openScreenItems = new();

        public ChangeBlockStateEventPacket(EventProtocolProvider eventProtocolProvider, IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _inventorySubscriptionStore = inventorySubscriptionStore;
            _openScreenQueue = new OpenScreenBlockStateQueue(inventorySubscriptionStore);
        }

        public void Load()
        {
            ServerContext.WorldBlockDatastore.OnBlockStateChange.Subscribe(OnBlockStateChange);
            ServerContext.WorldBlockUpdateEvent.OnBlockRemoveEvent.Subscribe(OnBlockRemove);
            ServerContext.WorldBlockUpdateEvent.OnBlockPlaceEvent.Subscribe(OnBlockPlace);
            ServerContext.WorldBlockUpdateEvent.OnTickEndStatesCommitted.Subscribe(_ => BroadcastPendingStates());
        }

        private void OnBlockStateChange((WorldBlockData blockData, IBlockStateObservable source) change)
        {
            var pos = change.blockData.BlockPositionInfo.OriginalPos;
            // silent-ok: 発火元が画面専用で購読者ゼロなら状態生成は不要 / OpenScreenBlockStateAllocationTest
            // A screen-only source needs no snapshot when nobody is subscribed
            if (change.source is IOpenScreenOnlyBlockStateDetail && !_inventorySubscriptionStore.HasBlockSubscribers(pos)) return;

            // 通知時点で読み、tick途中の状態と遷移前の値を残す
            // Capture at notification time to preserve mid-tick states and pre-transition values
            QueueChangedState((change.blockData.Block.GetBlockState(), change.blockData));
        }

        // 通知を受けたら、全員向けの差分と購読者向けの画面用全項目を溜める
        // On each notice, queue the broadcast diff and all screen items for subscribers
        internal void QueueChangedState((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            BlockStateBundleWriter.CollectAll(state.state, _allItems);
            BlockStateBundleWriter.SplitByDelivery(_allItems, state.state, _everyoneItems, _openScreenItems);
            _ledger.TakeChanges(pos, _everyoneItems, _changedItems);
            if (0 < _changedItems.Count) _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_changedItems, pos, BlockStateMessageKind.Changed)));

            // silent-ok: 画面用の項目か購読者がいなければ直列化しない / OpenScreenBlockStateDeliveryTest・OpenScreenBlockStateAllocationTest
            // Skip serialization when there are no screen items or subscribers
            if (_openScreenItems.Count == 0 || !_inventorySubscriptionStore.HasBlockSubscribers(pos)) return;
            _openScreenQueue.QueueChanges(pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen));
        }

        // 初期pull経路専用。差分スキップをせず、全員向けの全項目を溜める(画面を開いた人向けの項目は載せない)
        // Initial-pull path only: queues every broadcast item without the diff skip (open-screen items are not carried)
        public void QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            BlockStateBundleWriter.CollectAll(state.state, _allItems);
            BlockStateBundleWriter.SplitByDelivery(_allItems, state.state, _everyoneItems, _openScreenItems);
            // 初期pullで送った全員向けの値を次の差分の基準にする
            // Use the broadcast values sent by the initial pull as the next diff baseline
            _ledger.RememberSent(pos, _everyoneItems);

            // 全員向けの項目が1つも無いブロックでも、空の全項目を送る(受け手が「全項目を受け取った」と分かるように)
            // Even a block without any broadcast item sends an empty full state, so the receiver knows it has received one
            _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_everyoneItems, pos, BlockStateMessageKind.Full)));
        }

        // 画面を開いたプレイヤーへ、そのブロックの画面用の項目の現在値をtick末尾に1回送る
        // Sends the current values of the block's open-screen items once, at the tick end, to the player who opened its screen
        public void QueueOpenScreenStateForPlayer(int playerId, Vector3Int pos)
        {
            _openScreenQueue.QueueCurrentValueRequest(playerId, pos);
        }

        // tick末尾の通知で送る。全員向けは変化0件なら送らない。画面を開いた人向けはプレイヤーごとの束
        // Sent on the tick-end signal; the broadcast is skipped when nothing changed, and open-screen deliveries go as one bundle per player
        private void BroadcastPendingStates()
        {
            if (0 < _pendingStates.Count)
            {
                var payload = BlockStateBundleWriter.BuildBundle(_pendingStates);
                _pendingStates.Clear();
                _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
            }
            _openScreenQueue.Flush(_eventProtocolProvider, EventTag);
        }

        // ブロック削除時に差分記録と溜めた状態を掃除する。放置すると同座標に再設置された別ブロックへ旧状態が届きうる
        // Clean up the diff record and the pending state on removal; otherwise a block re-placed at the same position could receive stale state
        private void OnBlockRemove(BlockRemoveProperties properties)
        {
            ForgetPosition(properties.BlockData.BlockPositionInfo.OriginalPos);
        }

        // Destroy中発火でstale再登録された場合に備え、設置時にも同座標の記録を掃除する
        // Also clear on placement in case Destroy() re-registers a stale entry at this position
        private void OnBlockPlace(BlockPlaceProperties properties)
        {
            ForgetPosition(properties.BlockData.BlockPositionInfo.OriginalPos);
        }

        private void ForgetPosition(Vector3Int pos)
        {
            _ledger.Forget(pos);
            _pendingStates.RemoveAll(pending => pending.pos == pos);
            _openScreenQueue.Forget(pos);
        }
    }
}
