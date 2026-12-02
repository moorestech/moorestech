using Core.Master;

namespace Game.Block.Interface.Component
{
    // 打ち上げ口（発射台・拠点）が1回に運ぶ積荷と個数。個数は打ち上げ口ごとのブロックパラメータが持つ
    // A payload and the count a launch site (pad or base) carries per trip; each site's block parameter owns the count
    public readonly struct OrbitalPayloadTripCount
    {
        public readonly ItemId PayloadItemId;
        public readonly int CountPerTrip;

        public OrbitalPayloadTripCount(ItemId payloadItemId, int countPerTrip)
        {
            PayloadItemId = payloadItemId;
            CountPerTrip = countPerTrip;
        }
    }
}
