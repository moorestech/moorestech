using System.Collections.Generic;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using MessagePack;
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

        public ChangeBlockStateEventPacket(EventProtocolProvider eventProtocolProvider)
        {
            _eventProtocolProvider = eventProtocolProvider;
        }

        public void Load()
        {
            ServerContext.WorldBlockDatastore.OnBlockStateChange.Subscribe(QueueChangedState);
            ServerContext.WorldBlockUpdateEvent.OnBlockRemoveEvent.Subscribe(OnBlockRemove);
            ServerContext.WorldBlockUpdateEvent.OnBlockPlaceEvent.Subscribe(OnBlockPlace);
            ServerContext.WorldBlockUpdateEvent.OnTickEndStatesCommitted.Subscribe(_ => BroadcastPendingStates());
        }

        // 購読経路用。前回から変わった項目だけを溜め、何も変わっていなければ溜めない
        // Subscription path: queues only the items changed since the last time, and nothing when none changed
        public void QueueChangedState((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.TakeChanges(pos, state.state, _changedItems);
            if (_changedItems.Count == 0) return;
            _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_changedItems, pos, BlockStateMessageKind.Changed)));
        }

        // 初期pull経路専用。差分スキップをせず全項目を溜める
        // Initial-pull path only: queues every item without the diff skip
        public void QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.Remember(pos, state.state);
            _pendingStates.Add((pos, MessagePackSerializer.Serialize(new BlockStateMessagePack(state.state.CurrentStateDetails, pos, BlockStateMessageKind.Full))));
        }

        // tick末尾の通知で1回送る。変化0件なら送らない
        // Sent once on the tick-end signal; nothing is sent for a tick without changes
        private void BroadcastPendingStates()
        {
            if (_pendingStates.Count == 0) return;

            var payload = BlockStateBundleWriter.BuildBundle(_pendingStates);
            _pendingStates.Clear();
            _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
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
        }
    }
}
