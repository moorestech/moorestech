using Game.Context;
using Game.Gear.Common;
using Game.Gear.Sync;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Message;
using Game.Train.Unit;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.GearNetworkSync
{
    // tick本体の最後に、そのtickの歯車の外部入力の変化を列車の連番を1つ使って全員へ送る。差分が空でも送り、クライアントが複製を1tick進める合図になる
    // At the end of the tick body, broadcasts that tick's gear input changes under one train sequence id; sent even when empty, as the client's cue to advance its replica one tick
    // 網をtick末尾で作り直したら、境界ハッシュより前に作り直し後の全量を次の連番で送る。クライアントは同tickの差分を再生した後にこの全量で複製を組み直す
    // When the networks are rebuilt at the tick end, the rebuilt full state goes out under the next sequence id before the boundary hash; the client replays that tick's diff, then re-assembles its replica from this full state
    public sealed class GearNetworkTickEventPacket : IBootInitializable
    {
        public const string TickDiffEventTag = "va:event:gearNetworkTickDiff";
        public const string RebuiltFullStateEventTag = "va:event:gearNetworkRebuiltFullState";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IGearNetworkLookup _gearNetworkLookup;
        private readonly GearTickUpdater _gearTickUpdater;
        private readonly TrainUpdateService _trainUpdateService;

        public GearNetworkTickEventPacket(
            EventProtocolProvider eventProtocolProvider,
            IGearNetworkLookup gearNetworkLookup,
            GearTickUpdater gearTickUpdater,
            TrainUpdateService trainUpdateService)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _gearNetworkLookup = gearNetworkLookup;
            _gearTickUpdater = gearTickUpdater;
            _trainUpdateService = trainUpdateService;
        }

        public void Load()
        {
            _gearTickUpdater.OnTickDiffPublished.Subscribe(OnTickDiffPublished);
            _gearNetworkLookup.OnTopologyRebuilt.Subscribe(_ => OnTopologyRebuilt());

            #region Internal

            void OnTopologyRebuilt()
            {
                var message = new GearNetworkFullStateMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.NextTickSequenceId(), _gearNetworkLookup.CaptureFullState());
                _eventProtocolProvider.AddBroadcastEvent(RebuiltFullStateEventTag, MessagePackSerializer.Serialize(message));
            }

            #endregion
        }

        // 連番はそれぞれ1つ消費する。割り当てた連番は必ず送る(送らないと欠番になりクライアントが止まる)
        // Each send consumes one sequence id, and an issued id is always sent (an unsent one is a gap that stops the client)
        private void OnTickDiffPublished(GearTickDiff diff)
        {
            // 差分の入れ物は次の歯車tickで使い回されるので、この場で通信形へ写す
            // The diff instance is reused at the next gear tick, so it is copied into the wire form right here
            var message = new GearNetworkTickDiffMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.NextTickSequenceId(), diff);
            _eventProtocolProvider.AddBroadcastEvent(TickDiffEventTag, MessagePackSerializer.Serialize(message));
        }
    }
}
