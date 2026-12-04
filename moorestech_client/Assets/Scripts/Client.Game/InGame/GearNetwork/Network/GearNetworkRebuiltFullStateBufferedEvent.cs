using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Game.Gear.Sync.State;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 列車の順序待ちキューに載る、網を作り直したtickの全量。流された時点で複製を全量から組み直す(そのtickの差分は先に再生済み)
    // The rebuilt tick's full state on the train's ordered buffer; re-assembles the replica from it when flushed (that tick's diff was already replayed)
    public sealed class GearNetworkRebuiltFullStateBufferedEvent : ITrainTickBufferedEvent
    {
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private readonly ulong _tickUnifiedId;
        private readonly GearNetworkFullState _fullState;

        public GearNetworkRebuiltFullStateBufferedEvent(GearNetworkClientCache cache, TrainUnitFutureMessageBuffer futureMessageBuffer, TrainSynchronizationDiagnostics diagnostics, ulong tickUnifiedId, GearNetworkFullState fullState)
        {
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _diagnostics = diagnostics;
            _tickUnifiedId = tickUnifiedId;
            _fullState = fullState;
        }

        public void Apply()
        {
            // 自己矛盾した全量からは複製を組めない。古い複製のまま進めると次の差分の歯車番号がずれるので、列車と同じ恒久停止に入る
            // A self-contradicting full state cannot be assembled; going on with the old replica would shift the next diff's gear indices, so enter the same permanent stop as the train
            if (_cache.ApplyFullState(_fullState)) return;
            _diagnostics.RecordReplicaDivergence(_tickUnifiedId, "GearNetwork");
            _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkRebuiltFullStateInconsistent");
        }
    }
}
