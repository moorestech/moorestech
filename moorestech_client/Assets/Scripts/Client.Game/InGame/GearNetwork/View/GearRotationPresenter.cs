using System;
using System.Collections.Generic;
using Client.Game.InGame.Block;
using Game.Block.Interface;
using Game.Gear.Sync.Replica;

namespace Client.Game.InGame.GearNetwork.View
{
    // 歯車の複製が1tick進んだ回だけ、各歯車の回転をそのブロックの表示部品へ押し込む。tick間の補間はしない(回転角は表示部品が毎フレーム進める)
    // Whenever the gear replica has advanced one tick, pushes each gear's rotation into that block's display parts; no interpolation between ticks (the parts advance the angle every frame)
    // 呼び出しは購読でなく、パイプの水位と同じ場所(TrainUnitClientSimulator)から毎フレーム明示的に行う
    // Not driven by a subscription: TrainUnitClientSimulator calls this every frame in the same explicit order as the pipe water level
    public sealed class GearRotationPresenter
    {
        private static readonly IGearRotationReceiver[] NoReceivers = Array.Empty<IGearRotationReceiver>();

        private readonly GearNetworkClientCache _cache;
        private readonly BlockGameObjectDataStore _blockGameObjectDataStore;

        // BlockInstanceId→受け口。網を作り直しても使い回し、ブロックが消えた分は作り直しのたびに落とす
        // BlockInstanceId → receivers; reused across rebuilds, entries of removed blocks are dropped at each rebind
        private Dictionary<int, GearBlockReceivers> _receiversByBlockInstanceId = new();

        // 歯車番号→受け口。複製を組み直すたびに作り直す。表示物がまだ無い番号は null のまま、見つかるまで毎回引き直す
        // Gear index → receivers, rebuilt per replica assembly; an index whose block object does not exist yet stays null and is looked up again until found
        private GearNetworkReplica _boundReplica;
        private GearBlockReceivers[] _receiversByGear = Array.Empty<GearBlockReceivers>();
        private int _shownReplicaTickVersion;

        public GearRotationPresenter(GearNetworkClientCache cache, BlockGameObjectDataStore blockGameObjectDataStore)
        {
            _cache = cache;
            _blockGameObjectDataStore = blockGameObjectDataStore;
        }

        // 計算済みの複製がまだ無い間と、前回の表示から1tickも進んでいない間は何もしない。読むのは最後に計算を済ませた複製だけ
        // Does nothing while no computed replica exists yet or no tick has advanced since the last display; only the last computed replica is read
        public void UpdateAll()
        {
            var replica = _cache.ReadableReplica;
            if (replica == null || _cache.ReplicaTickVersion == _shownReplicaTickVersion) return;
            _shownReplicaTickVersion = _cache.ReplicaTickVersion;

            var graph = replica.Graph;
            if (!ReferenceEquals(_boundReplica, replica)) Rebind();

            for (var i = 0; i < graph.GearCount; i++)
            {
                // 受け口の無い歯車(回転を見せる部品の無いブロック)は値を読まない
                // Skip reading gears whose block has no receivers (no part shows rotation)
                var receivers = ResolveReceivers(i);
                if (receivers == null || receivers.Receivers.Length == 0) continue;
                var reading = graph.ReadGear(i);
                foreach (var receiver in receivers.Receivers) receiver.SetGearRotation(reading);
            }

            #region Internal

            // 新しい複製の歯車番号へ、覚えている受け口を BlockInstanceId で引き直す
            // Re-map remembered receivers onto the new replica's gear indices by BlockInstanceId
            void Rebind()
            {
                _boundReplica = replica;
                _receiversByGear = new GearBlockReceivers[graph.GearCount];
                var survivors = new Dictionary<int, GearBlockReceivers>(graph.GearCount);
                for (var i = 0; i < graph.GearCount; i++)
                {
                    var blockInstanceId = graph.GearBlockInstanceIds[i];
                    // 撤去済みのブロックの受け口は Unity の null 判定で外れ、次の引き直しで新しい表示に繋がる
                    // Receivers of a destroyed block drop out through Unity's null check and bind to the new object on the next lookup
                    if (!_receiversByBlockInstanceId.TryGetValue(blockInstanceId, out var remembered) || remembered.Block == null) continue;
                    _receiversByGear[i] = remembered;
                    survivors.Add(blockInstanceId, remembered);
                }
                _receiversByBlockInstanceId = survivors;
            }

            GearBlockReceivers ResolveReceivers(int gearIndex)
            {
                var receivers = _receiversByGear[gearIndex];
                if (receivers != null && receivers.Block != null) return receivers;

                // silent-ok: 表示物がまだ無い歯車(設置イベントの到着前)は次に複製が進んだ回に引き直す / 録画テストの歯車の回転で気づく
                var blockInstanceId = graph.GearBlockInstanceIds[gearIndex];
                if (!_blockGameObjectDataStore.TryGetBlockGameObject(new BlockInstanceId(blockInstanceId), out var block)) return null;
                var found = block.GetComponentsInChildren<IGearRotationReceiver>(true);
                receivers = new GearBlockReceivers(block, found.Length == 0 ? NoReceivers : found);
                _receiversByGear[gearIndex] = receivers;
                _receiversByBlockInstanceId[blockInstanceId] = receivers;
                return receivers;
            }

            #endregion
        }

        // 歯車ブロック1つの表示物と、その子にある受け口
        // One gear block's object and the receivers among its children
        private sealed class GearBlockReceivers
        {
            public readonly BlockGameObject Block;
            public readonly IGearRotationReceiver[] Receivers;

            public GearBlockReceivers(BlockGameObject block, IGearRotationReceiver[] receivers)
            {
                Block = block;
                Receivers = receivers;
            }
        }
    }
}
