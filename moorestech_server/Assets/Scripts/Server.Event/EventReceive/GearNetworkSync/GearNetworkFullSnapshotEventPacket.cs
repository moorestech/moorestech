using Game.Context;
using Game.Gear.Sync;
using Game.Gear.Sync.Message;
using Game.Train.Unit;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.GearNetworkSync
{
    // 接続登録時に、歯車網の全量をその接続へ送る。列車・ベルト・流体の全量と同じく、連番は消費せず発行済み最新の値をウォーターマークとして載せる(他の接続に欠番を作らない)
    // On connection registration, pushes the gear full state to that connection; like the train, belt and fluid snapshots it consumes no sequence id and carries the latest issued id as a watermark (no gaps for other connections)
    // 登録はtick末尾(入力の一括適用の中)で起きる。その時点の網は直前の歯車tickを終えた状態で、溜まっている入力は次tickの差分で届く
    // Registration happens at the tick end (inside the batched input apply); the graph is then the state after the last gear tick, and the pending inputs arrive with the next tick's diff
    public sealed class GearNetworkFullSnapshotEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:gearNetworkFullSnapshot";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IGearNetworkLookup _gearNetworkLookup;
        private readonly TrainUpdateService _trainUpdateService;

        public GearNetworkFullSnapshotEventPacket(
            EventProtocolProvider eventProtocolProvider,
            IGearNetworkLookup gearNetworkLookup,
            TrainUpdateService trainUpdateService)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _gearNetworkLookup = gearNetworkLookup;
            _trainUpdateService = trainUpdateService;
        }

        public void Load()
        {
            _eventProtocolProvider.OnPlayerEventStreamRegistered.Subscribe(PushFullSnapshot);
        }

        private void PushFullSnapshot(int playerId)
        {
            var message = new GearNetworkFullStateMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.GetCurrentTickSequenceId(), _gearNetworkLookup.CaptureFullState());
            _eventProtocolProvider.AddEvent(playerId, EventTag, MessagePackSerializer.Serialize(message));
        }
    }
}
