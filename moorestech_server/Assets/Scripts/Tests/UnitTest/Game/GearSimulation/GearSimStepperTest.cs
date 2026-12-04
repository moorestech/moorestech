using Game.Gear.Common;
using Game.Gear.Simulation;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation
{
    public class GearSimStepperTest
    {
        [Test]
        public void 発電機1台と噛み合う歯車は歯数比の回転数で逆向きに回る()
        {
            // 歯10の発電機(10rpm)に歯20の歯車を噛み合わせる
            // A 20-tooth gear meshes with a 10-tooth generator at 10 rpm
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.TryResolveRotation(gear, out var rpm, out var isClockwise));
            Assert.AreEqual(5f, rpm);
            Assert.IsFalse(isClockwise);
            Assert.AreEqual(GearNetworkStopReason.None, graph.NetworkStates[0].StopReason);
            // 要求動力 = 要求トルク(5/10) × 回転数5、供給 = 100 × 10
            // Demand = required torque (5/10) × rpm 5, supply = 100 × 10
            Assert.AreEqual(2.5f, graph.NetworkStates[0].DemandPower);
            Assert.AreEqual(1000f, graph.NetworkStates[0].AvailablePower);
            Assert.AreEqual(0.0025f, graph.NetworkStates[0].NetworkLoadRate);
        }

        [Test]
        public void シャフトは同じ向き同じ回転数で回る()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var shaft = graphs.AddShaft();
            graphs.Connect(generator, shaft, false);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.TryResolveRotation(shaft, out var rpm, out var isClockwise));
            Assert.AreEqual(10f, rpm);
            Assert.IsTrue(isClockwise);
        }

        [Test]
        public void 発電機の無い網は発電機なしで止まり回転を解決しない()
        {
            var graphs = new GearSimTestGraphs();
            var gearA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var gearB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(gearA, gearB, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.NetworkStates[0].StopReason);
            Assert.IsFalse(graph.NetworkHasOrigin[0]);
            Assert.IsFalse(graph.TryResolveRotation(gearA, out var rpm, out _));
            Assert.AreEqual(0f, rpm);
            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.ReadNetworkInfo(0).StopReason);
        }

        [Test]
        public void 出力0の発電機だけの網は供給なしで止まる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 0f, 0f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.NoGeneration, graph.NetworkStates[0].StopReason);
            Assert.IsTrue(graph.NetworkStates[0].IsStopped);
        }

        [Test]
        public void 需要が供給を超えると過負荷で止まり回転数は0になる()
        {
            // 供給 0.1 × 10 = 1、需要 (10/10) × 10 = 10
            // Supply 0.1 × 10 = 1, demand (10/10) × 10 = 10
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 0.1f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.OverRequirePower, graph.NetworkStates[0].StopReason);
            Assert.IsTrue(graph.TryResolveRotation(gear, out var rpm, out _));
            Assert.AreEqual(0f, rpm);
            Assert.AreEqual(0f, graph.ReadGear(gear).CurrentTorque);
        }

        [Test]
        public void 入力を変えてdirtyにした網だけが計算し直される()
        {
            // 互いに繋がらない2つの網
            // Two networks that are not connected to each other
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            var gearB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generatorA, gearA, true);
            graphs.Connect(generatorB, gearB, true);
            var graph = graphs.Build();
            GearSimStepper.Step(graph);
            Assert.AreEqual(2, graph.NetworkCount);

            // 網Bの発電機だけ20rpmにし、網Bだけdirtyにする
            // Only network B's generator goes to 20 rpm and only network B is marked dirty
            graph.GearGenerateRpms[generatorB] = 20f;
            graph.NetworkDirty[graph.GearNetworkIndices[generatorB]] = true;
            GearSimStepper.Step(graph);

            Assert.AreEqual(10f, graph.ReadGear(gearA).CurrentRpm);
            Assert.AreEqual(20f, graph.ReadGear(gearB).CurrentRpm);
            Assert.IsFalse(graph.NetworkDirty[0]);
            Assert.IsFalse(graph.NetworkDirty[1]);
        }

        [Test]
        public void 要求倍率は要求動力と消費側の現在トルクに掛かる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();
            graph.GearTorqueRequestRates[gear] = 0.5f;

            GearSimStepper.Step(graph);

            // 要求トルク (10/10) × 0.5 = 0.5、要求動力 0.5 × 10 = 5
            // Required torque (10/10) × 0.5 = 0.5, demanded power 0.5 × 10 = 5
            Assert.AreEqual(5f, graph.NetworkStates[0].DemandPower);
            Assert.AreEqual(0.5f, graph.ReadGear(gear).CurrentTorque);
            Assert.AreEqual(100f, graph.ReadGear(generator).CurrentTorque);
            Assert.AreEqual(GearRole.Generator, graph.ReadGear(generator).Role);
            Assert.AreEqual(GearRole.Consumer, graph.ReadGear(gear).Role);
        }

        [Test]
        public void 速い方の発電機が原点になり同じ回転数なら番号の小さい方が原点になる()
        {
            // 同点fixture: 2台とも10rpmなら番号0が原点。番号1を20rpmにすると原点が替わる
            // Tie fixture: with both at 10 rpm index 0 is the origin; raising index 1 to 20 rpm switches the origin
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            var shaft = graphs.AddShaft();
            graphs.Connect(generatorA, shaft, false);
            graphs.Connect(shaft, generatorB, false);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);
            Assert.IsTrue(graph.NetworkHasOrigin[0]);
            Assert.AreEqual(generatorA, graph.NetworkOriginGears[0]);

            graph.GearGenerateRpms[generatorB] = 20f;
            graph.NetworkDirty[0] = true;
            GearSimStepper.Step(graph);
            Assert.AreEqual(generatorB, graph.NetworkOriginGears[0]);
            Assert.AreEqual(20f, graph.ReadGear(shaft).CurrentRpm);
        }
    }
}
