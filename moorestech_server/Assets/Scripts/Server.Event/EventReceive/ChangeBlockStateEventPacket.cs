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
    // tick内の状態変化を発生順に溜め、tick末尾に束ねて送信。束に載せるのは前回から変わった項目だけ
    // Queues block state changes in the order they happen and broadcasts them as one bundled event at tick end (ADR 0091); only the items changed since the last send are carried (ADR 0109)
    public class ChangeBlockStateEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:blockStatesTickBundle";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly BlockStateChangeLedger _ledger = new();

        // 変わった項目の受け皿。毎回の確保を避けるため使い回す
        // Receives the changed items; reused so no call allocates it
        private readonly List<KeyValuePair<string, byte[]>> _changedItems = new();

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

        // 購読経路用。前回から変わった項目だけを、全員向けと画面を開いた人向けに分けて溜める
        // Subscription path: queues only the items changed since the last time, split into broadcast and open-screen deliveries
        internal void QueueChangedState((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.TakeChanges(pos, state.state, _changedItems);
            if (_changedItems.Count == 0) return;
            BlockStateBundleWriter.SplitByDelivery(_changedItems, state.state, _everyoneItems, _openScreenItems);
            if (0 < _everyoneItems.Count) _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_everyoneItems, pos, BlockStateMessageKind.Changed)));

            // silent-ok: 誰も画面を開いていないブロックの画面用の項目は送らない(ADR 0109 の裁定そのもの)。直列化もしない / OpenScreenBlockStateDeliveryTest・OpenScreenBlockStateAllocationTest
            if (_openScreenItems.Count == 0 || !_inventorySubscriptionStore.HasBlockSubscribers(pos)) return;
            _openScreenQueue.QueueChanges(pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen));
        }

        // 初期pull経路専用。差分スキップをせず、全員向けの全項目を溜める(画面を開いた人向けの項目は載せない)
        // Initial-pull path only: queues every broadcast item without the diff skip (open-screen items are not carried)
        public void QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            BlockStateBundleWriter.CollectAll(state.state, _changedItems);
            BlockStateBundleWriter.SplitByDelivery(_changedItems, state.state, _everyoneItems, _openScreenItems);
            // 応答に含まれない画面用の項目は、差分基準を変えない
            // Screen-only items absent from the reply do not change their diff baseline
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
            _openScreenQueue.Flush(_eventProtocolProvider, EventTag, _ledger);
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
