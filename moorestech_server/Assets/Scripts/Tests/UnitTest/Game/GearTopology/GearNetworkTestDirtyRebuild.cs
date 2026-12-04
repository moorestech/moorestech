using System.Collections.Generic;
using Core.Update;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.GearConnectOptionModule;
using NUnit.Framework;
using Tests.Util;

namespace Tests.UnitTest.Game.GearTopology
{
    // gear full rebuildの計算量境界を純粋単体テストで検証する
    // Verifies the gear full-rebuild complexity bound in pure unit tests
    public class GearNetworkTestDirtyRebuild
    {
        [Test]
        public void 一回の再構築は各登録gearの隣接を一度だけ列挙する()
        {
            var datastore = new GearNetworkDatastore();
            var a = new FakeGear(1);
            var b = new FakeGear(2);
            var c = new FakeGear(3);
            var removed = new FakeGear(4);
            FakeGear.ConnectEachOther(a, b);
            FakeGear.ConnectEachOther(b, c);

            // add/remove履歴ではなく境界時点のlive登録だけをBFS対象にする
            // Run BFS over only the live registry at the boundary, not add/remove history
            datastore.AddGear(removed);
            datastore.RemoveGear(removed);
            datastore.AddGear(a);
            datastore.AddGear(b);
            datastore.AddGear(c);
            datastore.RebuildIfDirty();

            Assert.AreEqual(1, a.AdjacencyEnumerationCount);
            Assert.AreEqual(1, b.AdjacencyEnumerationCount);
            Assert.AreEqual(1, c.AdjacencyEnumerationCount);
            Assert.AreEqual(0, removed.AdjacencyEnumerationCount);
            Assert.IsTrue(datastore.TryGetGearNetwork(a.BlockInstanceId, out var networkA));
            Assert.IsTrue(datastore.TryGetGearNetwork(c.BlockInstanceId, out var networkC));
            Assert.AreSame(networkA, networkC);
        }

        [Test]
        public void dirtyでない再構築は適用済みmapを維持する()
        {
            var datastore = new GearNetworkDatastore();
            datastore.AddGear(new FakeGear(1));
            datastore.RebuildIfDirty();
            var appliedMap = GearNetworkDatastoreReflectionTestUtil.GetTopologyMap(datastore);

            datastore.RebuildIfDirty();

            Assert.AreSame(appliedMap, GearNetworkDatastoreReflectionTestUtil.GetTopologyMap(datastore));
        }

        // ロードでgearが登録され直すと次tick先頭で必ず再構築が走る。ここが乱数を引くと再生だけが乱数列を余分に進める
        // A load re-registers gears so the next tick head always rebuilds; drawing randomness here advances the stream on replay only
        [Test]
        public void 再構築は乱数状態を進めず網IDを連結成分の最小ブロックIDにする()
        {
            var datastore = new GearNetworkDatastore();
            var first = new FakeGear(22);
            var second = new FakeGear(11);
            FakeGear.ConnectEachOther(first, second);
            datastore.AddGear(first);
            datastore.AddGear(second);
            datastore.AddGear(new FakeGear(33));

            GameRandom.Reseed(7UL);
            var beforeState = GameRandom.ExportState();
            datastore.RebuildIfDirty();

            CollectionAssert.AreEqual(beforeState, GameRandom.ExportState(), "歯車網の再構築が乱数を消費している");
            Assert.IsTrue(datastore.TryGetGearNetwork(first.BlockInstanceId, out var network));
            Assert.AreEqual(11, network.NetworkId.AsPrimitive(), "網IDが連結成分の最小ブロックIDになっていない");
        }

        private sealed class FakeGear : IGearEnergyTransformer
        {
            private readonly List<GearConnect> _connections = new();

            public FakeGear(int id)
            {
                BlockInstanceId = new BlockInstanceId(id);
            }

            public BlockInstanceId BlockInstanceId { get; }
            public RPM CurrentRpm => new(0);
            public Torque CurrentTorque => new(0);
            public bool IsCurrentClockwise => true;
            public bool IsDestroy { get; private set; }
            public int AdjacencyEnumerationCount { get; private set; }

            public static void ConnectEachOther(FakeGear a, FakeGear b)
            {
                a._connections.Add(new GearConnect(b, new GearConnectOption(false, null), new GearConnectOption(false, null)));
                b._connections.Add(new GearConnect(a, new GearConnectOption(false, null), new GearConnectOption(false, null)));
            }

            public GearSimConsumption SimConsumption => GearSimConsumption.None;
            public float TorqueRequestRate => 1f;

            public Torque GetRequiredTorque(RPM rpm, bool isClockwise)
            {
                return new Torque(0);
            }

            public void NotifyStateChanged()
            {
            }

            public List<GearConnect> GetGearConnects()
            {
                AdjacencyEnumerationCount++;
                return _connections;
            }

            public void Destroy()
            {
                IsDestroy = true;
            }
        }
    }
}
