using System;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using UniRx;

namespace Client.Game.InGame.GearNetwork
{
    // クライアントが持つ歯車網の複製。全量で組み、毎tickの差分で進め、照合用のハッシュを出す
    // The client's replica of the gear networks: assembled from a full state, advanced by per-tick diffs, hashed for verification
    public sealed class GearNetworkClientCache
    {
        // 途中参加の全量が届くまでは無い。順序待ちの仕組みがその前のイベントを流さないので、差分が先に来ることは無い
        // Absent until the join-time full state arrives; the ordered buffer flushes nothing before it, so no diff can come first
        public GearNetworkReplica Replica { get; private set; }

        // 組み直しとtickで進む版。UIはこの版の変化で読み直す
        // Advances on re-assembly and tick; the UI re-reads on its change
        public int ReplicaVersion { get; private set; }

        // 差分で1tick計算した回だけ進む版。回転の表示はこの版の変化で値を押し込む
        // Advances only when a diff computed one tick; the rotation display pushes values on its change
        public int ReplicaTickVersion { get; private set; }

        // 表示とUIが読む複製。最後に計算を済ませた複製を指し、作り直し直後の計算前の複製(全部の網が回転数0)には差し替えない。作り直しが何tick続いても、毎tickの差分で計算した直後の複製がここに入る
        // The replica the views and UI read: the last one that has computed, never swapped to an uncomputed one right after a rebuild (every network at rpm 0); however many ticks rebuilds continue, each tick's just-computed replica lands here
        public GearNetworkReplica ReadableReplica { get; private set; }

        public IObservable<int> OnReplicaVersionChanged => _replicaVersionChanged;
        private readonly Subject<int> _replicaVersionChanged = new();

        // 全量が自己矛盾していたら複製を差し替えず false を返す(理由は組み立て側がログ済み)
        // Leaves the replica untouched and returns false when the full state contradicts itself (the assembler already logged why)
        public bool ApplyFullState(GearNetworkFullState fullState)
        {
            if (!GearNetworkReplicaAssembler.TryAssemble(fullState, out var replica)) return false;
            Replica = replica;
            ReplicaVersion++;
            _replicaVersionChanged.OnNext(ReplicaVersion);
            return true;
        }

        // サーバーと同じtickを再生する。falseは複製がサーバーと食い違った印
        // Replays the same tick as the server; false marks the replica as diverged from the server
        public bool ApplyTickDiff(GearTickDiff diff)
        {
            var consistent = Replica.Tick(diff);
            ReadableReplica = Replica;
            ReplicaVersion++;
            ReplicaTickVersion++;
            _replicaVersionChanged.OnNext(ReplicaVersion);
            return consistent;
        }

        public uint ComputeCurrentHash()
        {
            return GearNetworkStateHash.Compute(Replica.Graph);
        }

        // 歯車1つの今の回転。複製が無い間、歯車でないブロックは false
        // One gear's current rotation; false without a replica or for a block that is not a gear
        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            reading = GearRotationReading.Stopped;
            // silent-ok: 計算済みの複製がまだ無い間・歯車でないブロックは「歯車ではない」と答える / 複製の版の通知で読み手が読み直す
            if (ReadableReplica == null || !ReadableReplica.Graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            reading = ReadableReplica.Graph.ReadGear(gearIndex);
            return true;
        }

        // 歯車が属する網の集計(需要・供給・稼働率・停止理由)。複製が無い間、歯車でないブロックは false
        // The aggregate (demand, supply, load rate, stop reason) of the network a gear belongs to; false without a replica or for a non-gear block
        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            info = GearNetworkInfo.CreateEmpty();
            // silent-ok: 計算済みの複製がまだ無い間・歯車でないブロックは網に属さない / 複製の版の通知で読み手が読み直す
            if (ReadableReplica == null || !ReadableReplica.Graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            info = ReadableReplica.Graph.ReadNetworkInfo(ReadableReplica.Graph.GearNetworkIndices[gearIndex]);
            return true;
        }
    }
}
