using Game.Gear.Tick;

namespace Game.Gear.Sync.State
{
    // 全量に載せる網1つの計算結果。回転比は載せず、原点の歯車番号から複製が探索し直す
    // One network's computed state in the full state; ratios are not carried, the replica re-walks them from the origin gear index
    public readonly struct GearNetworkSnapshot
    {
        public readonly bool IsDirty;

        // 原点の発電機があるか、と、その歯車番号。原点が無い網は探索結果を持たず、番号は 0 で意味を持たない
        // Whether the network has an origin generator, and its gear index; a network without one holds no traversal result and the index is a meaningless 0
        public readonly bool HasOrigin;
        public readonly int OriginGearIndex;
        public readonly GearNetworkRuntimeState State;

        public GearNetworkSnapshot(bool isDirty, bool hasOrigin, int originGearIndex, GearNetworkRuntimeState state)
        {
            IsDirty = isDirty;
            HasOrigin = hasOrigin;
            OriginGearIndex = originGearIndex;
            State = state;
        }
    }
}
