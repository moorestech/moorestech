using Game.Gear.Simulation;
using Game.Gear.Sync.State;

namespace Game.Gear.Sync.Replica
{
    // 全量から網の配列を作る。歯車と接続をそのままの並びで写し、網はサーバーと同じ関数(GearSimGraphBuilder)で作るので番号が一致する
    // Builds the graph arrays from the full state: gears and connections are copied in order and networks come from the same function as the server (GearSimGraphBuilder), so indices match
    public static class GearNetworkReplicaAssembler
    {
        public static GearNetworkReplica Assemble(GearNetworkFullState fullState)
        {
            var graph = GearSimGraphBuilder.Build(fullState.Gears, fullState.ConnectionStarts, fullState.ConnectionTargets, fullState.ConnectionIsReverse);

            // 網ごとの計算結果を写し、原点を持つ網は回転比を探索し直す(探索は網の形と原点だけで決まる)
            // Copy each network's result, and re-walk the ratios of networks that have an origin (the walk depends only on topology and origin)
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                var snapshot = fullState.Networks[n];
                graph.NetworkDirty[n] = snapshot.IsDirty;
                graph.NetworkStates[n] = snapshot.State;
                if (snapshot.HasOrigin) GearSimRotationTraversal.Rebuild(graph, n, snapshot.OriginGearIndex);
            }

            return new GearNetworkReplica(graph);
        }
    }
}
