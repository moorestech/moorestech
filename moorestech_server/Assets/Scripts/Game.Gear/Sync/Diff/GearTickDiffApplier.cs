using Game.Gear.Simulation;

namespace Game.Gear.Sync.Diff
{
    // 差分の外部入力を網の配列へ書き、その歯車の網を計算し直す対象(dirty)にする。サーバーとクライアントの複製が同じ関数を呼ぶ
    // Writes a diff's external inputs into the graph arrays and marks each gear's network for recomputation (dirty); the server and the client replica call this same function
    public static class GearTickDiffApplier
    {
        public static void Apply(GearSimGraph graph, GearTickDiff diff)
        {
            for (var i = 0; i < diff.GeneratorOutputCount; i++)
            {
                var gear = diff.GeneratorGearIndices[i];
                graph.GearGenerateRpms[gear] = diff.GeneratorRpms[i];
                graph.GearGenerateTorques[gear] = diff.GeneratorTorques[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }

            for (var i = 0; i < diff.TorqueRequestRateCount; i++)
            {
                var gear = diff.TorqueRequestRateGearIndices[i];
                graph.GearTorqueRequestRates[gear] = diff.TorqueRequestRates[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }
        }
    }
}
