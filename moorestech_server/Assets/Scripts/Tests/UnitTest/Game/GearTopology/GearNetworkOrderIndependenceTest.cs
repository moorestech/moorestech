using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.GearConnectOptionModule;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearTopology
{
    // 同じ世界を、歯車の登録順と接続の追加順を変えて作っても、回転比とハッシュが同じになることを確かめる(Dictionary・HashSet の列挙順に結果が依存しない)
    // Verifies the same world built with different gear registration and connection insertion orders yields the same ratios and hash (no dependence on Dictionary or HashSet enumeration order)
    public class GearNetworkOrderIndependenceTest
    {
        [Test]
        public void 登録順と接続の追加順を変えても回転比とハッシュが同じ()
        {
            var forward = BuildAndTick(false);
            var reversed = BuildAndTick(true);

            Assert.AreEqual(forward.hash, reversed.hash, "state hash");
            CollectionAssert.AreEqual(forward.rpms, reversed.rpms, "rpm of each gear by id");
            CollectionAssert.AreEqual(forward.clockwise, reversed.clockwise, "direction of each gear by id");
            // 場面が空振りでないこと(輪の中の歯車が実際に回っている)
            // The scenario is not a no-op (gears in the cycle actually turn)
            Assert.AreEqual(10f, forward.rpms[2]);
        }

        // 発電機(1)—歯車(2)—歯車(3)—歯車(4)—発電機(1) の噛み合いの輪(偶数なので矛盾しない)と、歯車(3)から伸びるシャフト(5)、離れた歯車(6)
        // A meshing cycle generator(1) - gear(2) - gear(3) - gear(4) - generator(1) (even, so consistent), a shaft(5) off gear(3), and a detached gear(6)
        private static (uint hash, float[] rpms, bool[] clockwise) BuildAndTick(bool reverseOrder)
        {
            var gears = new Dictionary<int, OrderTestTransformer>
            {
                [1] = new OrderTestGenerator(1),
                [2] = new OrderTestGear(2),
                [3] = new OrderTestGear(3),
                [4] = new OrderTestGear(4),
                [5] = new OrderTestTransformer(5),
                [6] = new OrderTestGear(6),
            };

            var links = new List<(int a, int b, bool isReverse)> { (1, 2, true), (2, 3, true), (3, 4, true), (4, 1, true), (3, 5, false) };
            if (reverseOrder) links.Reverse();
            foreach (var (a, b, isReverse) in links)
            {
                // 逆順のときは、接続を張る向きも入れ替える(各歯車の接続リストの並びが変わる)
                // In reverse order the direction of adding is swapped too (the order inside each gear's connection list changes)
                if (reverseOrder) Connect(gears[b], gears[a], isReverse);
                else Connect(gears[a], gears[b], isReverse);
            }

            var datastore = new GearNetworkDatastore();
            var ids = new List<int> { 1, 2, 3, 4, 5, 6 };
            if (reverseOrder) ids.Reverse();
            foreach (var id in ids) datastore.AddGear(gears[id]);
            datastore.RebuildIfDirty();
            new GearTickUpdater(datastore).Update();

            var rpms = new float[7];
            var clockwise = new bool[7];
            for (var id = 1; id <= 6; id++)
            {
                Assert.IsTrue(datastore.TryGetGearNetwork(new BlockInstanceId(id), out var network));
                network.TryResolveRotation(new BlockInstanceId(id), out var rpm, out clockwise[id]);
                rpms[id] = rpm.AsPrimitive();
            }
            return (datastore.ComputeStateHash(), rpms, clockwise);
        }

        private static void Connect(OrderTestTransformer a, OrderTestTransformer b, bool isReverse)
        {
            a.Connections.Add(new GearConnect(b, new GearConnectOption(isReverse, null), new GearConnectOption(isReverse, null)));
            b.Connections.Add(new GearConnect(a, new GearConnectOption(isReverse, null), new GearConnectOption(isReverse, null)));
        }

        // 歯の無い歯車(シャフト)。歯車・発電機の偽物の土台でもある
        // A toothless gear (a shaft); also the base of the fake gear and generator
        private class OrderTestTransformer : IGearEnergyTransformer
        {
            public readonly List<GearConnect> Connections = new();

            public OrderTestTransformer(int id)
            {
                BlockInstanceId = new BlockInstanceId(id);
            }

            public BlockInstanceId BlockInstanceId { get; }
            public RPM CurrentRpm => new(0);
            public Torque CurrentTorque => new(0);
            public bool IsCurrentClockwise => true;
            public bool IsDestroy { get; private set; }
            public GearSimConsumption SimConsumption => GearSimConsumption.None;
            public float TorqueRequestRate => 1f;
            public Torque GetRequiredTorque(RPM rpm, bool isClockwise) => new(0);
            public void NotifyStateChanged() { }
            public List<GearConnect> GetGearConnects() => Connections;
            public void Destroy() => IsDestroy = true;
        }

        // 歯10の歯車
        // A 10-tooth gear
        private class OrderTestGear : OrderTestTransformer, IGear
        {
            public OrderTestGear(int id) : base(id) { }
            public int TeethCount => 10;
        }

        // 歯10・10rpm・トルク100 の発電機
        // A 10-tooth generator at 10 rpm and torque 100
        private sealed class OrderTestGenerator : OrderTestGear, IGearGenerator
        {
            public OrderTestGenerator(int id) : base(id) { }
            public RPM GenerateRpm => new(10f);
            public Torque GenerateTorque => new(100f);
            public bool GenerateIsClockwise => true;
            public bool RequiresContinuousTick => false;
            public void ConsumeGeneratorTick(float networkLoadRate) { }
        }
    }
}
