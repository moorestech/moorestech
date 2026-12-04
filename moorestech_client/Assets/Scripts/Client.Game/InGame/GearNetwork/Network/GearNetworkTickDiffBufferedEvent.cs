using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Game.Gear.Sync.Diff;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 列車の順序待ちキューに載る、1tick分の歯車差分。流された時点で複製をそのtickぶん進める
    // One tick's gear diff on the train's ordered buffer; advances the replica by that tick when flushed
    public sealed class GearNetworkTickDiffBufferedEvent : ITrainTickBufferedEvent
    {
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private readonly ulong _tickUnifiedId;
        private readonly GearTickDiff _diff;

        public GearNetworkTickDiffBufferedEvent(GearNetworkClientCache cache, TrainUnitFutureMessageBuffer futureMessageBuffer, TrainSynchronizationDiagnostics diagnostics, ulong tickUnifiedId, GearTickDiff diff)
        {
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _diagnostics = diagnostics;
            _tickUnifiedId = tickUnifiedId;
            _diff = diff;
        }

        public void Apply()
        {
            // 再現できない入力は複製の食い違い。再同期はせず、列車と同じ恒久停止に入る(理由は適用側がログ済み)
            // An input the replica cannot take is a divergence; no resync, the same permanent stop as the train (the applier logged the reason)
            if (_cache.ApplyTickDiff(_diff)) return;
            _diagnostics.RecordReplicaDivergence(_tickUnifiedId, "GearNetwork");
            _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkReplicaDiverged");
        }
    }
}
