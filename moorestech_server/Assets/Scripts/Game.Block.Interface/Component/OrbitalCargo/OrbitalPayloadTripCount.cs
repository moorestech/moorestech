using Core.Master;

namespace Game.Block.Interface.Component
{
    // 打ち上げ口が1回に運ぶ積荷と個数（個数は各ブロックが持つ）
    // A payload and per-trip count of a launch site; each block owns the count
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
