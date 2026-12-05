using System.Collections.Generic;
using Game.Context;
using Game.PlayerInventory.Interface.Subscription;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 通知ごとの画面用全項目をtick末尾まで溜め、その時点の購読者へ送る
    // Holds all screen items from each notice until tick end, then sends them to the current subscribers
    internal sealed class OpenScreenBlockStateQueue
    {
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;

        // 開いている間の通知（発生順）と、画面を開いたときの現在値の要求
        // Notices while open (in order of occurrence) and requests for the current value on opening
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

        // 通知時の状態を先に、画面を開いた際に要求された最新値を後に送る
        // Send the states from notices first, then the latest values requested on opening
        public void Flush(EventProtocolProvider eventProtocolProvider, string eventTag)
        {
            if (_pendingChanges.Count == 0 && _pendingCurrentValueRequests.Count == 0) return;

            // 通知の後に閉じた人へは送らない
            // Exclude anyone who closed after the notice but before delivery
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
                // Blocks without screen items (such as chests) have nothing to send on opening
                if (_openScreenItems.Count == 0) return;
                StatesOf(playerId).Add((pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen)));
            }

            #endregion
        }
    }
}
