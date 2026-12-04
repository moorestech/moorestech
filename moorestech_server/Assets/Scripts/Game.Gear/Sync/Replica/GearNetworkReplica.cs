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

        // サーバーと同じtickを再生する。差分の入力を書いてから1tick計算する。falseは複製がサーバーと食い違った印(理由は適用側がログ済み)
        // Replays the same tick as the server: write the diff's inputs, then compute one tick; false marks a divergence from the server (the applier already logged why)
        public bool Tick(GearTickDiff diff)
        {
            var consistent = GearTickDiffApplier.Apply(Graph, diff);
            GearSimStepper.Step(Graph);
            return consistent;
        }
    }
}
