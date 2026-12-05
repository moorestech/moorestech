using System.Collections.Generic;
using Game.Context;
using Game.PlayerInventory.Interface.Subscription;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 画面を開いているプレイヤーにだけ送るブロック状態を、tick末尾まで溜める。宛先は送る時点の購読者で決める
    // Holds, until the tick end, the block states that go only to players who have the block's screen open; recipients are the subscribers at send time
    internal sealed class OpenScreenBlockStateQueue
    {
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;

        // 開いている間の変化(発生順)と、開いた時点の現在値の要求
        // Changes while open (in order of occurrence) and requests for the current value at open time
        private readonly List<(Vector3Int pos, byte[] payload)> _pendingChanges = new();
        private readonly List<(int playerId, Vector3Int pos)> _pendingCurrentValueRequests = new();
        private readonly Dictionary<int, List<(Vector3Int pos, byte[] payload)>> _statesByPlayer = new();
        private readonly List<KeyValuePair<string, byte[]>> _allItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _everyoneItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _openScreenItems = new();

        public OpenScreenBlockStateQueue(IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _inventorySubscriptionStore = inventorySubscriptionStore;
        }

        public void QueueChanges(Vector3Int pos, byte[] payload)
        {
            _pendingChanges.Add((pos, payload));
        }

        public void QueueCurrentValueRequest(int playerId, Vector3Int pos)
        {
            _pendingCurrentValueRequests.Add((playerId, pos));
        }

        public void Forget(Vector3Int pos)
        {
            _pendingChanges.RemoveAll(pending => pending.pos == pos);
            _pendingCurrentValueRequests.RemoveAll(request => request.pos == pos);
        }

        // tick末尾に、プレイヤーごとの束にして送る。変化を先に、開いた時点の現在値(tick末尾の最新)を後に並べる
        // At the tick end, sends one bundle per player: changes first, then the open-time current values (the newest at the tick end)
        public void Flush(EventProtocolProvider eventProtocolProvider, string eventTag, BlockStateChangeLedger ledger)
        {
            if (_pendingChanges.Count == 0 && _pendingCurrentValueRequests.Count == 0) return;

            // 変わった時点でなく、送る今の時点で購読している人へ送る(変わった後に閉じた人へは送らない)
            // Recipients are those subscribed now at send time, not at change time (nothing goes to a player who closed after the change)
            foreach (var (pos, payload) in _pendingChanges)
            {
                foreach (var playerId in SubscribersOf(pos)) StatesOf(playerId).Add((pos, payload));
            }
            foreach (var (playerId, pos) in _pendingCurrentValueRequests) AddCurrentValue(playerId, pos);
            _pendingChanges.Clear();
            _pendingCurrentValueRequests.Clear();

            foreach (var (playerId, states) in _statesByPlayer)
            {
                if (states.Count == 0) continue;
                eventProtocolProvider.AddEvent(playerId, eventTag, BlockStateBundleWriter.BuildBundle(states));
                states.Clear();
            }

            #region Internal

            List<int> SubscribersOf(Vector3Int pos)
            {
                return _inventorySubscriptionStore.GetSubscribers(new BlockInventorySubInventoryIdentifier(pos));
            }

            List<(Vector3Int pos, byte[] payload)> StatesOf(int playerId)
            {
                if (_statesByPlayer.TryGetValue(playerId, out var states)) return states;
                states = new List<(Vector3Int pos, byte[] payload)>();
                _statesByPlayer[playerId] = states;
                return states;
            }

            void AddCurrentValue(int playerId, Vector3Int pos)
            {
                // 開いた合図の後、同じtickのうちに閉じた人には送らない
                // Nothing goes to a player who closed again within the same tick after the open cue
                if (!SubscribersOf(pos).Contains(playerId))
                {
                    Debug.Log($"[BlockState] player {playerId} が座標{pos}の画面を既に閉じているため、開いた時点の状態を送りませんでした");
                    return;
                }
                var blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos);
                if (blockData == null)
                {
                    Debug.Log($"[BlockState] 座標{pos}にブロックが無いため、画面を開いた時点の状態を送りませんでした（player {playerId}）");
                    return;
                }

                var state = blockData.Block.GetBlockState();
                BlockStateBundleWriter.CollectAll(state, _allItems);
                BlockStateBundleWriter.SplitByDelivery(_allItems, state, _everyoneItems, _openScreenItems);
                // silent-ok: 画面用の項目を持たないブロック(チェスト等)は開いても送るものが無い / OpenScreenBlockStateDeliveryTest
                if (_openScreenItems.Count == 0) return;
                StatesOf(playerId).Add((pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen)));

                // 画面用だけ古い基準を捨て、元の値への遷移も次の通知で送る
                // Drop only the screen baseline so a subsequent return to the old value is sent
                ledger.ForgetItems(pos, _openScreenItems);
            }

            #endregion
        }
    }
}
