using ClassLibrary;
using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // 歯車網の決定的なハッシュ。歯車・網ごとに独立したハッシュを作り、順序に依存しない加算で畳む(ElementHash。列車・ベルト・流体と同じ部品)
    // Deterministic hash of the gear networks: each gear and network gets an independent hash folded by order-independent addition (ElementHash, shared with train, belt and fluid)
    // 混ぜるのは tick で変わる項目(外部入力・回転比・網の計算結果)と件数だけ。歯数・消費の係数・接続は再構築まで変わらず、全量送信で揃うので載せない
    // Only the fields that change per tick (inputs, ratios, network results) and the counts are mixed; teeth, consumption coefficients and connections stay fixed until a rebuild and are settled by the full-state send
    public static class GearNetworkStateHash
    {
        private const uint GearSeed = 0x67656172;
        private const uint NetworkSeed = 0x676E6574;

        public static uint Compute(GearSimGraph graph)
        {
            unchecked
            {
                var sum = ElementHash.Count(GearSeed, graph.GearCount) + ElementHash.Count(NetworkSeed, graph.NetworkCount);
                for (var i = 0; i < graph.GearCount; i++) sum += GearElement(graph, i);
                for (var n = 0; n < graph.NetworkCount; n++) sum += NetworkElement(graph, n);
                return sum;
            }
        }

        private static uint GearElement(GearSimGraph graph, int gearIndex)
        {
            var hash = ElementHash.Begin(GearSeed, gearIndex);
            hash = ElementHash.Add(hash, graph.GearTorqueRequestRates[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearGenerateRpms[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearGenerateTorques[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearHasRotation[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearSignedRatios[gearIndex]);
            return ElementHash.Finish(hash);
        }

        private static uint NetworkElement(GearSimGraph graph, int networkIndex)
        {
            var state = graph.NetworkStates[networkIndex];
            var hash = ElementHash.Begin(NetworkSeed, networkIndex);
            hash = ElementHash.Add(hash, graph.NetworkDirty[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkHasOrigin[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkOriginGears[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkHasDirectionConflict[networkIndex]);
            hash = ElementHash.Add(hash, state.IsStopped);
            hash = ElementHash.Add(hash, (int)state.StopReason);
            hash = ElementHash.Add(hash, state.DemandPower);
            hash = ElementHash.Add(hash, state.AvailablePower);
            hash = ElementHash.Add(hash, state.NetworkLoadRate);
            hash = ElementHash.Add(hash, state.OriginRpm);
            return ElementHash.Finish(hash);
        }
    }
}
