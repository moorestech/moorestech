using Client.Game.InGame.Train.Network;
using Game.Gear.Sync.Diff;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 列車の順序待ちキューに載る、1tick分の歯車差分。流された時点で複製をそのtickぶん進める
    // One tick's gear diff on the train's ordered buffer; advances the replica by that tick when flushed
    public sealed class GearNetworkTickDiffBufferedEvent : ITrainTickBufferedEvent
    {
        private readonly GearNetworkClientCache _cache;
        private readonly GearTickDiff _diff;

        public GearNetworkTickDiffBufferedEvent(GearNetworkClientCache cache, GearTickDiff diff)
        {
            _cache = cache;
            _diff = diff;
        }

        public void Apply()
        {
            _cache.ApplyTickDiff(_diff);
        }
    }
}
