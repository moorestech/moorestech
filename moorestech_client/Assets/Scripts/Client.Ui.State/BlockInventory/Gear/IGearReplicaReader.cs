using System;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Ui.State.BlockInventory.Gear
{
    /// <summary>
    /// 歯車網の複製の読み口。本番は GearNetworkClientCache、テストは偽物に差し替える
    /// Read port of the gear network replica; production is GearNetworkClientCache, tests swap in a fake
    /// </summary>
    public interface IGearReplicaReader
    {
        IObservable<Unit> OnReplicaChanged { get; }

        // 複製に居る歯車だけ真
        // True only for a gear present in the replica
        bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading);

        // 歯車が属する網の集計。複製に居る歯車だけ真
        // The aggregate of the gear's network; true only for a gear present in the replica
        bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info);
    }
}
