using System;
using System.Collections.Generic;
using Client.Ui.State.BlockInventory.Gear;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Tests.Ui.State.BlockInventory.Common
{
    // テスト用の歯車の複製。登録した歯車だけが「居る」ことになる
    // A gear replica for tests; only registered gears exist
    public sealed class FakeGearReplicaReader : IGearReplicaReader
    {
        private readonly Dictionary<BlockInstanceId, GearRotationReading> _gears = new();
        private readonly Dictionary<BlockInstanceId, GearNetworkInfo> _networks = new();
        private readonly Subject<Unit> _onReplicaChanged = new();

        public IObservable<Unit> OnReplicaChanged => _onReplicaChanged;

        public void SetGear(BlockInstanceId blockInstanceId, GearRotationReading reading, GearNetworkInfo network)
        {
            _gears[blockInstanceId] = reading;
            _networks[blockInstanceId] = network;
            _onReplicaChanged.OnNext(Unit.Default);
        }

        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            if (_gears.TryGetValue(blockInstanceId, out reading)) return true;
            reading = GearRotationReading.Stopped;
            return false;
        }

        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            if (_networks.TryGetValue(blockInstanceId, out info)) return true;
            info = GearNetworkInfo.CreateEmpty();
            return false;
        }
    }
}
