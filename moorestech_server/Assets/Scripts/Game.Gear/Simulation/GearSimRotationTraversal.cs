using System;

namespace Game.Gear.Simulation
{
    // 原点の発電機から接続をたどり、各歯車の符号付き回転比と、輪になった所の食い違いを網の配列へ書く
    // Walks connections from the origin generator, writing each gear's signed ratio and the conflicts found at cycle closures into the graph arrays
    // 結果は網の形と原点だけで決まる(入力の値に依らない)ので、複製は全量の「原点の歯車番号」から同じ結果を作り直せる
    // The result depends only on the topology and the origin (never on input values), so a replica rebuilds the same result from the full state's origin gear index
    public static class GearSimRotationTraversal
    {
        public static void Rebuild(GearSimGraph graph, int networkIndex, int originGear)
        {
            Clear(graph, networkIndex);
            graph.NetworkHasOrigin[networkIndex] = true;
            graph.NetworkOriginGears[networkIndex] = originGear;
            var originClockwise = graph.GearGenerateIsClockwise[originGear];
            var conflictStart = graph.NetworkConflictStarts[networkIndex];

            // 原点は比 +1。再帰の代わりに(歯車, 次に見る接続)のスタックで深さ優先にたどる
            // The origin has ratio +1; a stack of (gear, next connection) walks depth-first in place of recursion
            graph.GearHasRotation[originGear] = true;
            graph.GearSignedRatios[originGear] = 1f;
            var stackGears = graph.TraversalStackGears;
            var stackCursors = graph.TraversalStackCursors;
            stackGears[0] = originGear;
            stackCursors[0] = graph.ConnectionStarts[originGear];
            var depth = 1;
            var hasDirectionConflict = false;
            while (0 < depth)
            {
                var source = stackGears[depth - 1];
                var cursor = stackCursors[depth - 1];
                if (cursor == graph.ConnectionStarts[source + 1])
                {
                    depth--;
                    continue;
                }
                stackCursors[depth - 1] = cursor + 1;

                // 別の網の歯車へ出ていく接続はたどらない(一方向だけの接続があると、別の網の歯車の回転比を上書きしてしまうため)
                // A connection leaving the network is not followed (with a one-way connection it would overwrite the ratio of a gear in another network)
                var target = graph.ConnectionTargets[cursor];
                if (graph.GearNetworkIndices[target] != networkIndex) continue;

                // 噛み合いは符号を反転し、歯のある歯車どうしなら歯数比で大きさも変える
                // A meshing connection flips the sign, and between toothed gears also scales the magnitude by the teeth ratio
                var sourceRatio = graph.GearSignedRatios[source];
                float signedRatio;
                if (graph.ConnectionIsReverse[cursor])
                {
                    var magnitudeRatio = graph.GearHasTeeth[target] && graph.GearHasTeeth[source]
                        ? (float)graph.GearTeethCounts[source] / graph.GearTeethCounts[target]
                        : 1f;
                    signedRatio = -sourceRatio * magnitudeRatio;
                }
                else
                {
                    signedRatio = sourceRatio;
                }

                // 訪問済みなら輪が閉じた所。符号が違えば逆回転の衝突で打ち切り、同符号の大きさの差は毎tickの判定用に残す
                // A visited gear closes a cycle: a sign mismatch is a reverse-rotation conflict that ends the walk, a same-sign magnitude difference is kept for the per-tick check
                if (graph.GearHasRotation[target])
                {
                    var visitedRatio = graph.GearSignedRatios[target];
                    if ((visitedRatio >= 0f) != (signedRatio >= 0f))
                    {
                        hasDirectionConflict = true;
                        break;
                    }
                    var magnitudeDiff = Math.Abs(Math.Abs(visitedRatio) - Math.Abs(signedRatio));
                    if (magnitudeDiff > 0f)
                    {
                        graph.RatioConflicts[conflictStart + graph.NetworkConflictCounts[networkIndex]] = magnitudeDiff;
                        graph.NetworkConflictCounts[networkIndex]++;
                    }
                    continue;
                }

                // 原点以外の発電機は、求めた向きが発電の向きと違えば衝突
                // A non-origin generator conflicts when the computed direction disagrees with its generating direction
                var computedClockwise = signedRatio >= 0f ? originClockwise : !originClockwise;
                if (graph.GearIsGenerator[target] && graph.GearGenerateIsClockwise[target] != computedClockwise)
                {
                    hasDirectionConflict = true;
                    break;
                }

                graph.GearHasRotation[target] = true;
                graph.GearSignedRatios[target] = signedRatio;
                stackGears[depth] = target;
                stackCursors[depth] = graph.ConnectionStarts[target];
                depth++;
            }
            graph.NetworkHasDirectionConflict[networkIndex] = hasDirectionConflict;
        }

        // 探索結果を捨てる。発電機が居なくなった網は古い比を残さない(ハッシュが全量から組んだ複製と一致するように)
        // Drops the traversal result; a network that lost its generators keeps no stale ratios, so its hash matches a replica assembled from a full state
        public static void Clear(GearSimGraph graph, int networkIndex)
        {
            for (var m = graph.NetworkGearStarts[networkIndex]; m < graph.NetworkGearStarts[networkIndex + 1]; m++)
            {
                var gear = graph.NetworkGears[m];
                graph.GearHasRotation[gear] = false;
                graph.GearSignedRatios[gear] = 0f;
            }
            graph.NetworkHasOrigin[networkIndex] = false;
            graph.NetworkOriginGears[networkIndex] = 0;
            graph.NetworkHasDirectionConflict[networkIndex] = false;
            graph.NetworkConflictCounts[networkIndex] = 0;
        }
    }
}
