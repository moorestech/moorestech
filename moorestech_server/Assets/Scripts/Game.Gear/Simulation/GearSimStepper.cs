using System;
using Game.Gear.Common;
using Game.Gear.Tick;
using UnityEngine;

namespace Game.Gear.Simulation
{
    // 入力が変わった網(dirty)だけを1tick計算する。結果は入力と網の形だけで決まるので、どの網を計算したかが違っても状態は同じになる
    // Computes one tick for only the networks whose inputs changed (dirty); the result depends only on inputs and topology, so the state is the same whichever networks were computed
    public static class GearSimStepper
    {
        // 旧実装の回転数一致の閾値(0.1)をそのまま使う
        // The legacy rpm equality threshold (0.1) kept as-is
        private const float RpmConflictThreshold = 0.1f;

        public static void Step(GearSimGraph graph)
        {
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                if (!graph.NetworkDirty[n]) continue;
                graph.NetworkDirty[n] = false;
                StepNetwork(graph, n);
            }
        }

        private static void StepNetwork(GearSimGraph graph, int networkIndex)
        {
            var start = graph.NetworkGearStarts[networkIndex];
            var end = graph.NetworkGearStarts[networkIndex + 1];

            // 最も速い発電機を原点にする。同じ回転数なら番号の小さい方(BlockInstanceIdの小さい方)
            // The fastest generator is the origin; a tie goes to the smaller index (the smaller BlockInstanceId)
            var hasOrigin = false;
            var origin = 0;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (!graph.GearIsGenerator[gear]) continue;
                if (hasOrigin && graph.GearGenerateRpms[gear] <= graph.GearGenerateRpms[origin]) continue;
                hasOrigin = true;
                origin = gear;
            }

            // 発電機が無ければ探索結果を捨てて停止する
            // Without any generator the traversal result is dropped and the network stops
            if (!hasOrigin)
            {
                GearSimRotationTraversal.Clear(graph, networkIndex);
                Stop(graph, networkIndex, GearNetworkStopReason.NoGenerator, 0f, 0f);
                return;
            }

            // 探索は原点が替わったときだけやり直す
            // The traversal is redone only when the origin switches
            if (!graph.NetworkHasOrigin[networkIndex] || graph.NetworkOriginGears[networkIndex] != origin) GearSimRotationTraversal.Rebuild(graph, networkIndex, origin);

            var originRpm = graph.GearGenerateRpms[origin];
            if (graph.NetworkHasDirectionConflict[networkIndex] || IsRpmConflicted(graph, networkIndex, originRpm))
            {
                Stop(graph, networkIndex, GearNetworkStopReason.Rocked, 0f, 0f);
                return;
            }

            // 消費側の要求動力を番号順に足す(探索が届かなかった歯車は比0なので回転数0)
            // Sum the consumers' demanded power in index order (a gear the traversal never reached has ratio 0, hence rpm 0)
            var demandPower = 0f;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (graph.GearIsGenerator[gear]) continue;
                var rpm = Math.Abs(graph.GearSignedRatios[gear]) * originRpm;
                var requiredTorque = GearSimTorqueFormula.CalcConsumerTorque(graph.GearConsumptions[gear], rpm, graph.GearTorqueRequestRates[gear]);
                demandPower += requiredTorque * rpm;
            }

            var availablePower = 0f;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (!graph.GearIsGenerator[gear]) continue;
                availablePower += graph.GearGenerateTorques[gear] * graph.GearGenerateRpms[gear];
            }

            // 供給0は需要に関わらず停止、需要が供給を超えても停止
            // Zero supply stops regardless of demand, and so does demand above supply
            if (availablePower == 0)
            {
                Stop(graph, networkIndex, GearNetworkStopReason.NoGeneration, demandPower, availablePower);
                return;
            }
            if (demandPower > availablePower)
            {
                Stop(graph, networkIndex, GearNetworkStopReason.OverRequirePower, demandPower, availablePower);
                return;
            }

            var networkLoadRate = Mathf.Min(1, demandPower / availablePower);
            graph.NetworkStates[networkIndex] = new GearNetworkRuntimeState(false, GearNetworkStopReason.None, demandPower, availablePower, networkLoadRate, originRpm);
        }

        private static bool IsRpmConflicted(GearSimGraph graph, int networkIndex, float originRpm)
        {
            var conflictStart = graph.NetworkConflictStarts[networkIndex];
            for (var i = 0; i < graph.NetworkConflictCounts[networkIndex]; i++)
            {
                if (graph.RatioConflicts[conflictStart + i] * originRpm > RpmConflictThreshold) return true;
            }
            return false;
        }

        private static void Stop(GearSimGraph graph, int networkIndex, GearNetworkStopReason stopReason, float demandPower, float availablePower)
        {
            graph.NetworkStates[networkIndex] = new GearNetworkRuntimeState(true, stopReason, demandPower, availablePower, 0f, 0f);
        }
    }
}
