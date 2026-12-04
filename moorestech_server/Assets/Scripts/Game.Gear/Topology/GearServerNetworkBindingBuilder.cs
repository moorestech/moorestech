using System;
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UnityEngine;

namespace Game.Gear.Topology
{
    // 登録済みの歯車から、網の配列と実体の対応を一度に作る。歯車1つにつき接続の列挙は1回だけ
    // Builds the graph arrays and the object binding from the registered gears in one pass; each gear's connections are enumerated exactly once
    internal static class GearServerNetworkBindingBuilder
    {
        public static GearServerNetworkBinding Build(ICollection<IGearEnergyTransformer> registeredGears)
        {
            // 歯車をBlockInstanceId昇順に並べ、その添字を歯車番号にする(登録の履歴に結果が依存しないように)
            // Sort gears by ascending BlockInstanceId and use the index as the gear number, so nothing depends on registration history
            var gears = new IGearEnergyTransformer[registeredGears.Count];
            registeredGears.CopyTo(gears, 0);
            Array.Sort(gears, static (a, b) => a.BlockInstanceId.CompareTo(b.BlockInstanceId));
            var indexById = new Dictionary<BlockInstanceId, int>(gears.Length);
            for (var i = 0; i < gears.Length; i++) indexById.Add(gears[i].BlockInstanceId, i);

            // 歯車ごとに形と今の入力を写し、接続を「接続先の番号昇順・同じ接続先なら反転しない方が先」に並べる
            // Per gear, copy its shape and current inputs, and lay its connections out by ascending target index, non-reversing first on a tie
            var specs = new GearSimGearSpec[gears.Length];
            var connectionStarts = new int[gears.Length + 1];
            var connectionTargets = new List<int>();
            var connectionIsReverse = new List<bool>();
            var gearConnections = new List<(int target, bool isReverse)>();
            for (var i = 0; i < gears.Length; i++)
            {
                specs[i] = CreateSpec(gears[i]);
                gearConnections.Clear();
                foreach (var connect in gears[i].GetGearConnects())
                {
                    // silent-ok: 登録に無い接続先(撤去の途中など)は網に入れない。旧実装の連結成分の探索と同じ扱い / 既存の GearNetworkTestDirtyRebuild が見る
                    if (!indexById.TryGetValue(connect.Transformer.BlockInstanceId, out var target)) continue;
                    gearConnections.Add((target, connect.Self.IsReverse && connect.Target.IsReverse));
                }
                gearConnections.Sort(static (x, y) => x.target != y.target ? x.target.CompareTo(y.target) : x.isReverse.CompareTo(y.isReverse));
                foreach (var connection in gearConnections)
                {
                    connectionTargets.Add(connection.target);
                    connectionIsReverse.Add(connection.isReverse);
                }
                connectionStarts[i + 1] = connectionTargets.Count;
            }

            var targets = connectionTargets.ToArray();
            ReportOneWayConnections(gears, connectionStarts, targets);
            var graph = GearSimGraphBuilder.Build(specs, connectionStarts, targets, connectionIsReverse.ToArray());

            // 網の読み口と、毎tick駆動が要る発電機の並びを作る
            // Create the network views and the list of generators needing per-tick driving
            var networks = new GearNetwork[graph.NetworkCount];
            var continuousGenerators = new List<IGearGenerator>();
            var continuousGeneratorNetworkIndices = new List<int>();
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                networks[n] = new GearNetwork(graph, n);
                for (var m = graph.NetworkGearStarts[n]; m < graph.NetworkGearStarts[n + 1]; m++)
                {
                    if (gears[graph.NetworkGears[m]] is not IGearGenerator generator || !generator.RequiresContinuousTick) continue;
                    continuousGenerators.Add(generator);
                    continuousGeneratorNetworkIndices.Add(n);
                }
            }

            return new GearServerNetworkBinding(graph, gears, networks, continuousGenerators.ToArray(), continuousGeneratorNetworkIndices.ToArray());

            #region Internal

            // 接続は両方向にあるのが前提(コネクタもチェーンも相手側へ同じ接続を張る)。片側だけの接続は網の分かれ方が登録の番号で変わるので、見つけたら開発者へ知らせる
            // Connections are expected in both directions (connectors and chains both mirror the link); a one-way connection makes the network split depend on indices, so report it to developers
            static void ReportOneWayConnections(IGearEnergyTransformer[] gears, int[] connectionStarts, int[] targets)
            {
                for (var from = 0; from < gears.Length; from++)
                {
                    for (var c = connectionStarts[from]; c < connectionStarts[from + 1]; c++)
                    {
                        var to = targets[c];
                        var hasReverse = false;
                        for (var r = connectionStarts[to]; r < connectionStarts[to + 1]; r++)
                        {
                            if (targets[r] == from) hasReverse = true;
                        }
                        if (!hasReverse) Debug.LogError($"[GearNetwork] gear {gears[from].BlockInstanceId} connects to gear {gears[to].BlockInstanceId} but not the other way round. The two may end up in different networks.");
                    }
                }
            }

            static GearSimGearSpec CreateSpec(IGearEnergyTransformer gear)
            {
                var hasTeeth = gear is IGear;
                var teethCount = gear is IGear toothed ? toothed.TeethCount : 0;
                if (gear is IGearGenerator generator)
                {
                    return new GearSimGearSpec(gear.BlockInstanceId.AsPrimitive(), hasTeeth, teethCount, true, generator.GenerateIsClockwise, gear.SimConsumption, gear.TorqueRequestRate, generator.GenerateRpm.AsPrimitive(), generator.GenerateTorque.AsPrimitive());
                }
                return new GearSimGearSpec(gear.BlockInstanceId.AsPrimitive(), hasTeeth, teethCount, false, true, gear.SimConsumption, gear.TorqueRequestRate, 0f, 0f);
            }

            #endregion
        }
    }
}
