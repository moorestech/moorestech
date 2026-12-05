using Game.Block.Interface;
using Game.Gear.Simulation;

namespace Game.Gear.Common
{
    // 噛み合いでつながったgearの連結成分1つの読み口。値は持たず、網の配列(GearSimGraph)から毎回読む
    // A read view of one connected component of meshed gears; holds no values and reads the graph arrays (GearSimGraph) each time
    public class GearNetwork
    {
        public readonly GearNetworkId NetworkId;

        private readonly GearSimGraph _graph;
        private readonly int _networkIndex;

        internal GearNetwork(GearSimGraph graph, int networkIndex)
        {
            _graph = graph;
            _networkIndex = networkIndex;

            // 網の中の歯車は番号昇順(=BlockInstanceId昇順)なので、先頭が最小のブロックID
            // Members are in ascending index (= ascending BlockInstanceId), so the first is the smallest block id
            var rootGear = graph.NetworkGears[graph.NetworkGearStarts[networkIndex]];
            NetworkId = GearNetworkId.FromComponentRootBlock(new BlockInstanceId(graph.GearBlockInstanceIds[rootGear]));
        }

        // 現在の需給集約情報。直近のtick計算の結果から組み立てる
        // Current aggregate supply-demand info, assembled from the latest tick result
        public GearNetworkInfo CurrentGearNetworkInfo => _graph.ReadNetworkInfo(_networkIndex);

        // gearの実RPMと絶対回転方向を導出する。停止時はRPM0（向きは維持）。未計算・探索外・generator不在なら false
        // Derives a gear's actual RPM and absolute direction; RPM is 0 while stopped (direction kept). Returns false when uncomputed, outside the traversal, or without a generator
        public bool TryResolveRotation(BlockInstanceId blockInstanceId, out RPM rpm, out bool isClockwise)
        {
            rpm = new RPM(0);
            isClockwise = true;
            if (!_graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            var resolved = _graph.TryResolveRotation(gearIndex, out var rpmValue, out isClockwise);
            rpm = new RPM(rpmValue);
            return resolved;
        }
    }
}
