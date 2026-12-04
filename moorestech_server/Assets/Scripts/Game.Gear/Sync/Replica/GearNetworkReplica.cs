using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;

namespace Game.Gear.Sync.Replica
{
    // 全量から組み立てた、ワールドを持たない歯車網の複製。クライアントはこれを毎tick進め、外部入力は差分で与える
    // A replica of the gear networks assembled from the full state without a world; the client ticks it and feeds external inputs from diffs
    public sealed class GearNetworkReplica
    {
        public readonly GearSimGraph Graph;

        public GearNetworkReplica(GearSimGraph graph)
        {
            Graph = graph;
        }

        public void Tick(GearTickDiff diff)
        {
            GearTickDiffApplier.Apply(Graph, diff);
            GearSimStepper.Step(Graph);
        }
    }
}
