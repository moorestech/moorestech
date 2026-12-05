using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // ワールド全体の歯車網のtick境界での全量。添字が歯車番号・網番号で、差分は歯車番号で指す
    // The full state of the world-wide gear networks at a tick boundary; indices are gear and network numbers, and diffs address gears by index
    public sealed class GearNetworkFullState
    {
        public readonly GearSimGearSpec[] Gears;
        public readonly int[] ConnectionStarts;
        public readonly int[] ConnectionTargets;
        public readonly bool[] ConnectionIsReverse;
        public readonly GearNetworkSnapshot[] Networks;

        public GearNetworkFullState(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse, GearNetworkSnapshot[] networks)
        {
            Gears = gears;
            ConnectionStarts = connectionStarts;
            ConnectionTargets = connectionTargets;
            ConnectionIsReverse = connectionIsReverse;
            Networks = networks;
        }
    }
}
