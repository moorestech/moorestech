using System;
using System.Collections.Generic;

namespace Game.Gear.Simulation
{
    // 歯車の列と接続の列から網(連結成分)を作る。サーバーの再構築と、クライアントの全量からの組み立てが同じ関数を通る
    // Builds networks (connected components) from the gear and connection columns; the server rebuild and the client's full-state assembly go through this same function
    public static class GearSimGraphBuilder
    {
        // gears は BlockInstanceId 昇順、接続は歯車ごとに接続先の番号昇順であること(呼び手の責務)
        // gears must be in ascending BlockInstanceId order and each gear's connections in ascending target index (the caller's duty)
        public static GearSimGraph Build(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse)
        {
            var gearCount = gears.Length;
            var gearNetworkIndices = new int[gearCount];
            for (var i = 0; i < gearCount; i++) gearNetworkIndices[i] = -1;

            // 未所属の歯車を番号の小さい順に起点にし、接続を幅優先でたどって1つの網にする
            // Seed from unassigned gears in ascending index and walk connections breadth-first into one network
            var networkGears = new int[gearCount];
            var networkGearStarts = new List<int>();
            var queue = new int[gearCount];
            var written = 0;
            for (var seed = 0; seed < gearCount; seed++)
            {
                if (0 <= gearNetworkIndices[seed]) continue;
                var networkIndex = networkGearStarts.Count;
                networkGearStarts.Add(written);
                var head = 0;
                var tail = 0;
                queue[tail++] = seed;
                gearNetworkIndices[seed] = networkIndex;
                while (head < tail)
                {
                    var current = queue[head++];
                    for (var c = connectionStarts[current]; c < connectionStarts[current + 1]; c++)
                    {
                        var target = connectionTargets[c];
                        if (0 <= gearNetworkIndices[target]) continue;
                        gearNetworkIndices[target] = networkIndex;
                        queue[tail++] = target;
                    }
                }

                // 網の中の並びは到達順でなく番号昇順にする(需要の合算順を履歴から切り離す)
                // Members are stored in ascending index, not visit order, detaching the demand summation order from history
                Array.Sort(queue, 0, tail);
                Array.Copy(queue, 0, networkGears, written, tail);
                written += tail;
            }
            networkGearStarts.Add(written);

            // 比の食い違いの置き場は、網が持つ接続の本数ぶんを網ごとに連続で割り当てる(探索は接続1本につき高々1件しか記録しない)
            // Ratio-conflict storage is one contiguous range per network sized by its connection count (the traversal records at most one per connection)
            var networkCount = networkGearStarts.Count - 1;
            var networkConflictStarts = new int[networkCount];
            var conflictOffset = 0;
            for (var n = 0; n < networkCount; n++)
            {
                networkConflictStarts[n] = conflictOffset;
                for (var m = networkGearStarts[n]; m < networkGearStarts[n + 1]; m++)
                {
                    var gear = networkGears[m];
                    conflictOffset += connectionStarts[gear + 1] - connectionStarts[gear];
                }
            }

            return new GearSimGraph(gears, connectionStarts, connectionTargets, connectionIsReverse, gearNetworkIndices, networkGearStarts.ToArray(), networkGears, networkConflictStarts);
        }
    }
}
