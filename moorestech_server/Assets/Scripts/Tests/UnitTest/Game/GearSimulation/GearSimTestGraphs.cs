using System.Collections.Generic;
using Game.Gear.Simulation;

namespace Tests.UnitTest.Game.GearSimulation
{
    // 歯車と接続を足していき、並びの約束どおりの列にしてから網を作るテスト補助
    // Test helper that collects gears and connections, lays them out per the ordering contract, then builds the graph
    public sealed class GearSimTestGraphs
    {
        // 基準回転数10・基準トルク1・指数1の消費(回転数rでの要求トルクは r/10)
        // A consumption with base rpm 10, base torque 1 and exponent 1 (required torque at rpm r is r/10)
        public static readonly GearSimConsumption LinearConsumption = new(true, 10f, 0f, 1f, 1f, 1f);

        private readonly List<GearSimGearSpec> _gears = new();
        private readonly List<(int from, int to, bool isReverse)> _connections = new();

        // 追加順がそのまま歯車番号になるよう、BlockInstanceId は追加順の連番にする
        // BlockInstanceIds are sequential in add order so the add order is the gear index
        public int AddGenerator(int teethCount, float rpm, float torque)
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, true, teethCount, true, true, GearSimConsumption.None, 1f, rpm, torque));
            return _gears.Count - 1;
        }

        public int AddGear(int teethCount, GearSimConsumption consumption)
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, true, teethCount, false, true, consumption, 1f, 0f, 0f));
            return _gears.Count - 1;
        }

        public int AddShaft()
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, false, 0, false, true, GearSimConsumption.None, 1f, 0f, 0f));
            return _gears.Count - 1;
        }

        // 接続は両方向に張る
        // A connection is registered in both directions
        public void Connect(int a, int b, bool isReverse)
        {
            _connections.Add((a, b, isReverse));
            _connections.Add((b, a, isReverse));
        }

        public GearSimGraph Build()
        {
            // 歯車ごとに接続先の番号昇順・同じ接続先なら反転しない方を先に並べる
            // Per gear: ascending target index, the non-reversing connection first on a tie
            _connections.Sort((x, y) =>
            {
                if (x.from != y.from) return x.from.CompareTo(y.from);
                if (x.to != y.to) return x.to.CompareTo(y.to);
                return x.isReverse.CompareTo(y.isReverse);
            });
            var starts = new int[_gears.Count + 1];
            var targets = new int[_connections.Count];
            var isReverse = new bool[_connections.Count];
            for (var c = 0; c < _connections.Count; c++)
            {
                starts[_connections[c].from + 1]++;
                targets[c] = _connections[c].to;
                isReverse[c] = _connections[c].isReverse;
            }
            for (var g = 0; g < _gears.Count; g++) starts[g + 1] += starts[g];
            return GearSimGraphBuilder.Build(_gears.ToArray(), starts, targets, isReverse);
        }
    }
}
