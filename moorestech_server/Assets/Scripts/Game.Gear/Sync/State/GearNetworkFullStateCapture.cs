using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // 網の配列から全量(送受信する形)を切り出す。途中参加と再構築tickの全量送信だけが使う
    // Cuts the full state (the wire form) out of the graph arrays; only the join-time and rebuilt-tick full-state sends use it
    public static class GearNetworkFullStateCapture
    {
        public static GearNetworkFullState Capture(GearSimGraph graph)
        {
            var gears = new GearSimGearSpec[graph.GearCount];
            for (var i = 0; i < gears.Length; i++)
            {
                gears[i] = new GearSimGearSpec(
                    graph.GearBlockInstanceIds[i], graph.GearHasTeeth[i], graph.GearTeethCounts[i], graph.GearIsGenerator[i], graph.GearGenerateIsClockwise[i],
                    graph.GearConsumptions[i], graph.GearTorqueRequestRates[i], graph.GearGenerateRpms[i], graph.GearGenerateTorques[i]);
            }

            var networks = new GearNetworkSnapshot[graph.NetworkCount];
            for (var n = 0; n < networks.Length; n++)
            {
                networks[n] = new GearNetworkSnapshot(graph.NetworkDirty[n], graph.NetworkHasOrigin[n], graph.NetworkOriginGears[n], graph.NetworkStates[n]);
            }

            // 接続の列は網が再構築まで書き換えないが、送信後に受け手が持ち続けるので写して渡す
            // The graph never rewrites the connection columns until a rebuild, but the receiver keeps them, so copies are handed out
            return new GearNetworkFullState(gears, (int[])graph.ConnectionStarts.Clone(), (int[])graph.ConnectionTargets.Clone(), (bool[])graph.ConnectionIsReverse.Clone(), networks);
        }
    }
}
