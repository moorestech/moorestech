using Game.Gear.Simulation;
using Game.Gear.Sync.State;
using UnityEngine;

namespace Game.Gear.Sync.Replica
{
    // 全量から網の配列を作る。歯車と接続をそのままの並びで写し、網はサーバーと同じ関数(GearSimGraphBuilder)で作るので番号が一致する
    // Builds the graph arrays from the full state: gears and connections are copied in order and networks come from the same function as the server (GearSimGraphBuilder), so indices match
    public static class GearNetworkReplicaAssembler
    {
        // 全量が自己矛盾していたら false(理由はログ)。呼び手が同期の停止を決める
        // Returns false (with the reason logged) when the full state contradicts itself; the caller decides to stop the sync
        public static bool TryAssemble(GearNetworkFullState fullState, out GearNetworkReplica replica)
        {
            replica = null;
            if (!IsShapeValid()) return false;

            var graph = GearSimGraphBuilder.Build(fullState.Gears, fullState.ConnectionStarts, fullState.ConnectionTargets, fullState.ConnectionIsReverse);
            if (graph.NetworkCount != fullState.Networks.Length)
            {
                Debug.LogError($"[GearNetwork] full state carries {fullState.Networks.Length} networks but its connections form {graph.NetworkCount}; the full state is inconsistent.");
                return false;
            }

            // 網ごとの計算結果を写し、原点を持つ網は回転比を探索し直す(探索は網の形と原点だけで決まる)
            // Copy each network's result, and re-walk the ratios of networks that have an origin (the walk depends only on topology and origin)
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                var snapshot = fullState.Networks[n];
                var origin = snapshot.OriginGearIndex;
                if (snapshot.HasOrigin && (origin < 0 || graph.GearCount <= origin || !graph.GearIsGenerator[origin] || graph.GearNetworkIndices[origin] != n))
                {
                    Debug.LogError($"[GearNetwork] full state names gear {origin} as the origin of network {n}, which is not a generator of that network; the full state is inconsistent.");
                    return false;
                }
                graph.NetworkDirty[n] = snapshot.IsDirty;
                graph.NetworkStates[n] = snapshot.State;
                if (snapshot.HasOrigin) GearSimRotationTraversal.Rebuild(graph, n, origin);
            }

            replica = new GearNetworkReplica(graph);
            return true;

            #region Internal

            bool IsShapeValid()
            {
                var gearCount = fullState.Gears.Length;
                var connectionCount = fullState.ConnectionTargets.Length;
                if (fullState.ConnectionStarts.Length != gearCount + 1 || fullState.ConnectionStarts[0] != 0 || fullState.ConnectionStarts[gearCount] != connectionCount || fullState.ConnectionIsReverse.Length != connectionCount)
                {
                    Debug.LogError($"[GearNetwork] full state connection columns do not match its {gearCount} gears; the full state is inconsistent.");
                    return false;
                }
                for (var g = 0; g < gearCount; g++)
                {
                    if (fullState.ConnectionStarts[g + 1] < fullState.ConnectionStarts[g] || (0 < g && fullState.Gears[g].BlockInstanceId <= fullState.Gears[g - 1].BlockInstanceId))
                    {
                        Debug.LogError($"[GearNetwork] full state gear {g} breaks the ascending BlockInstanceId or connection range order; the full state is inconsistent.");
                        return false;
                    }
                }
                for (var c = 0; c < connectionCount; c++)
                {
                    if (fullState.ConnectionTargets[c] < 0 || gearCount <= fullState.ConnectionTargets[c])
                    {
                        Debug.LogError($"[GearNetwork] full state connection {c} targets gear {fullState.ConnectionTargets[c]} (gears: {gearCount}); the full state is inconsistent.");
                        return false;
                    }
                }
                return true;
            }

            #endregion
        }
    }
}
