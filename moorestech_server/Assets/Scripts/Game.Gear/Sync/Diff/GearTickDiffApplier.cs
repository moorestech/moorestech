using Game.Gear.Simulation;
using UnityEngine;

namespace Game.Gear.Sync.Diff
{
    // 差分の外部入力を網の配列へ書き、その歯車の網を計算し直す対象(dirty)にする。サーバーとクライアントの複製が同じ関数を呼ぶ
    // Writes a diff's external inputs into the graph arrays and marks each gear's network for recomputation (dirty); the server and the client replica call this same function
    public static class GearTickDiffApplier
    {
        // 範囲外の歯車番号、発電機でない歯車への出力は、網の形が食い違っている印。falseを返し、呼び手が停止を決める
        // An out-of-range gear index or an output for a non-generator marks a topology mismatch; returns false and the caller decides to stop
        public static bool Apply(GearSimGraph graph, GearTickDiff diff)
        {
            var consistent = true;
            for (var i = 0; i < diff.GeneratorOutputCount; i++)
            {
                var gear = diff.GeneratorGearIndices[i];
                if (gear < 0 || graph.GearCount <= gear || !graph.GearIsGenerator[gear])
                {
                    Debug.LogError($"[GearNetwork] got a generator output for gear {gear} (gears: {graph.GearCount}) that is not a generator in this graph; the graph has diverged from the sender.");
                    consistent = false;
                    continue;
                }
                graph.GearGenerateRpms[gear] = diff.GeneratorRpms[i];
                graph.GearGenerateTorques[gear] = diff.GeneratorTorques[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }

            for (var i = 0; i < diff.TorqueRequestRateCount; i++)
            {
                var gear = diff.TorqueRequestRateGearIndices[i];
                if (gear < 0 || graph.GearCount <= gear)
                {
                    Debug.LogError($"[GearNetwork] got a torque request rate for gear {gear} (gears: {graph.GearCount}); the graph has diverged from the sender.");
                    consistent = false;
                    continue;
                }
                graph.GearTorqueRequestRates[gear] = diff.TorqueRequestRates[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }
            return consistent;
        }
    }
}
