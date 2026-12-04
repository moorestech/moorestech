using System;
using Game.Gear.Common;
using Game.Gear.Simulation;

namespace Game.Gear.Topology
{
    // 網の配列と、その歯車番号・網番号に対応するサーバー側の実体(歯車コンポーネント・網の読み口)。作り直しのたびに丸ごと差し替える
    // The graph arrays plus the server objects behind each gear and network index (gear components, network views); swapped whole on every rebuild
    internal sealed class GearServerNetworkBinding
    {
        public readonly GearSimGraph Graph;

        // 歯車番号→歯車コンポーネント、網番号→網の読み口
        // Gear index → gear component, network index → network view
        public readonly IGearEnergyTransformer[] Gears;
        public readonly GearNetwork[] Networks;

        // 毎tick駆動が要る発電機と、その発電機が属する網の番号(網番号昇順・網の中は歯車番号昇順)
        // Generators needing per-tick driving and the network index each belongs to (ascending network, then ascending gear index)
        public readonly IGearGenerator[] ContinuousGenerators;
        public readonly int[] ContinuousGeneratorNetworkIndices;

        // そのtickに計算し直した網の印。状態通知の対象を決めるのに使う
        // Marks of the networks recomputed this tick, used to pick the gears to notify
        public readonly bool[] SteppedNetworks;

        public GearServerNetworkBinding(GearSimGraph graph, IGearEnergyTransformer[] gears, GearNetwork[] networks, IGearGenerator[] continuousGenerators, int[] continuousGeneratorNetworkIndices)
        {
            Graph = graph;
            Gears = gears;
            Networks = networks;
            ContinuousGenerators = continuousGenerators;
            ContinuousGeneratorNetworkIndices = continuousGeneratorNetworkIndices;
            SteppedNetworks = new bool[graph.NetworkCount];
        }

        public static GearServerNetworkBinding CreateEmpty()
        {
            return new GearServerNetworkBinding(GearSimGraph.CreateEmpty(), Array.Empty<IGearEnergyTransformer>(), Array.Empty<GearNetwork>(), Array.Empty<IGearGenerator>(), Array.Empty<int>());
        }
    }
}
