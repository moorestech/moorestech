using Game.Gear.Common;
using Game.Gear.Simulation;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation
{
    public class GearSimRotationTraversalTest
    {
        [Test]
        public void 噛み合いが3つで輪になるとロックで止まる()
        {
            // 発電機→A→B→発電機 と噛み合う奇数の輪は向きが矛盾する
            // An odd meshing cycle generator→A→B→generator contradicts in direction
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(10, GearSimConsumption.None);
            var gearB = graphs.AddGear(10, GearSimConsumption.None);
            graphs.Connect(generator, gearA, true);
            graphs.Connect(gearA, gearB, true);
            graphs.Connect(gearB, generator, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.NetworkHasDirectionConflict[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
            Assert.AreEqual(0f, graph.ReadGear(gearA).CurrentRpm);
        }

        [Test]
        public void 歯数比が合わない輪は回転数が閾値を超えるとロックで止まる()
        {
            // 発電機(歯10)→A(歯20)→シャフト→B(歯10)→発電機 の輪。Aは比0.5、Bは発電機から直接だと比1でシャフト経由だと0.5
            // Cycle generator(10)→A(20)→shaft→B(10)→generator: A has ratio 0.5, B is 1 straight from the generator but 0.5 through the shaft
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(20, GearSimConsumption.None);
            var shaft = graphs.AddShaft();
            var gearB = graphs.AddGear(10, GearSimConsumption.None);
            graphs.Connect(generator, gearA, true);
            graphs.Connect(gearA, shaft, false);
            graphs.Connect(shaft, gearB, false);
            graphs.Connect(gearB, generator, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsFalse(graph.NetworkHasDirectionConflict[0]);
            Assert.Less(0, graph.NetworkConflictCounts[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
        }

        [Test]
        public void 逆向きに発電する発電機が同じ軸に繋がるとロックで止まる()
        {
            // 2台の発電機(どちらも時計回り)を噛み合わせると、相手は反時計回りを求められる
            // Meshing two clockwise generators demands counter-clockwise from the other
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            graphs.Connect(generatorA, generatorB, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.NetworkHasDirectionConflict[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
        }

        [Test]
        public void 一方向だけの接続で別の網になった歯車の回転比は上書きされない()
        {
            // 歯車0(消費側)と、発電機1→歯車0 の一方向だけの接続。番号の小さい歯車0が先に起点になり、発電機1は別の網になる
            // Gear 0 (a consumer) and a one-way connection generator 1 → gear 0: gear 0 seeds first, so generator 1 ends up in another network
            var gears = new[]
            {
                new GearSimGearSpec(0, true, 10, false, true, GearSimConsumption.None, 1f, 0f, 0f),
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, 10f, 100f),
            };
            var graph = GearSimGraphBuilder.Build(gears, new[] { 0, 0, 1 }, new[] { 0 }, new[] { true });
            Assert.AreEqual(2, graph.NetworkCount);

            GearSimStepper.Step(graph);

            // 発電機の網の探索は歯車0へ出ていかない。歯車0は発電機なしの網のまま
            // The generator network's walk does not leave for gear 0, which stays in its generator-less network
            Assert.IsFalse(graph.GearHasRotation[0]);
            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.NetworkStates[graph.GearNetworkIndices[0]].StopReason);
            Assert.AreEqual(10f, graph.ReadGear(1).CurrentRpm);
        }

        [Test]
        public void 発電機が居なくなった網は古い回転比を残さない()
        {
            // 原点の探索結果を持った網を、発電機なしの状態に戻したときの配列を確かめる(Clear の単体確認)
            // Checks the arrays after a network holding a traversal result is cleared (Clear in isolation)
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimConsumption.None);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();
            GearSimStepper.Step(graph);
            Assert.AreEqual(-0.5f, graph.GearSignedRatios[gear]);

            GearSimRotationTraversal.Clear(graph, 0);

            Assert.IsFalse(graph.NetworkHasOrigin[0]);
            Assert.IsFalse(graph.GearHasRotation[gear]);
            Assert.AreEqual(0f, graph.GearSignedRatios[gear]);
        }
    }
}
