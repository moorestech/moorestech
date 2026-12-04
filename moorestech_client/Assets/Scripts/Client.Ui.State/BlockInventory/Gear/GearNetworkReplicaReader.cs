using System;
using Client.Game.InGame.GearNetwork;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Ui.State.BlockInventory.Gear
{
    /// <summary>
    /// 歯車の複製のキャッシュから読む本番の読み手
    /// The production reader that reads from the gear replica cache
    /// </summary>
    public sealed class GearNetworkReplicaReader : IGearReplicaReader
    {
        private readonly GearNetworkClientCache _cache;

        // 複製の適用（順序待ちキューの Apply）の中で表示を走らせないよう通知をメインスレッドの次の配送へ回す。読み出しは最後に計算を済ませた複製しか返さないので、通知の側では「計算済みか」を見ない
        // Defer to the main-thread dispatch so UI never runs inside the replica Apply (queue flush); reads only ever return the last computed replica, so the notification itself does not check "computed or not"
        public IObservable<Unit> OnReplicaChanged => _cache.OnReplicaVersionChanged.ObserveOnMainThread().AsUnitObservable();

        public GearNetworkReplicaReader(GearNetworkClientCache cache)
        {
            _cache = cache;
        }

        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            return _cache.TryReadGear(blockInstanceId, out reading);
        }

        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            return _cache.TryReadNetwork(blockInstanceId, out info);
        }
    }
}
