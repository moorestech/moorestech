using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Game.Context;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SpaceElevator;
using Game.SpaceElevator.Save;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tests.Module.TestMod;
using UnityEngine;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorTestUtil;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorConnectionTest;

namespace Tests.CombinedTest.Game.SpaceElevator
{
    // 接続に要るケーブルが接続済みの数で倍々に増える（ADR 0110）。テストmodは1基目100本・倍率2
    // The connection cost doubles per connected base (ADR 0110); the test mod uses 100 for the first and a multiplier of 2
    public class SpaceElevatorCableCostDoublingTest
    {
        [Test]
        public void 接続するたびに次の1基の本数が倍になる()
        {
            CreateServer();
            var service = ServerContext.GetService<SpaceElevatorConnectionService>();
            var pool = ServerContext.GetService<SpaceElevatorCablePool>();
            var bases = new[]
            {
                PlaceBase(new Vector3Int(0, 0, 0), ForUnitTestItemId.TestElevatorSatellite),
                PlaceBase(new Vector3Int(10, 0, 0), ForUnitTestItemId.TestElevatorSatellite),
                PlaceBase(new Vector3Int(20, 0, 0), ForUnitTestItemId.TestElevatorSatellite),
            };

            // 各基で1本足りないと拒否、ちょうどで接続できる
            // Each base is refused one cable short and connects at the exact amount
            var costs = new[] { 100, 200, 400 };
            for (var i = 0; i < bases.Length; i++)
            {
                Assert.AreEqual(costs[i], ReadDetail(bases[i]).RequiredCableCount);
                pool.Restore(new SpaceElevatorCablePoolSaveData { CableCount = costs[i] - 1 });
                Assert.AreEqual(SpaceElevatorConnectResult.InsufficientCable, service.Connect(bases[i]));
                pool.Restore(new SpaceElevatorCablePoolSaveData { CableCount = costs[i] });
                Assert.AreEqual(SpaceElevatorConnectResult.Connected, service.Connect(bases[i]));
                Assert.AreEqual(0, pool.Amount);
            }
            Assert.AreEqual(800, ReadDetail(bases[0]).RequiredCableCount);
        }

        [Test]
        public void 接続の直後に他の拠点の次の本数が更新される()
        {
            // プールの通知は接続済みにする前に走るので、接続後にも配り直しているかを見る
            // The pool notification fires before the base is marked connected, so check the push after connecting
            CreateServer();
            var service = ServerContext.GetService<SpaceElevatorConnectionService>();
            var first = PlaceBase(new Vector3Int(0, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            var other = PlaceBase(new Vector3Int(10, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            LaunchCables(250);
            Assert.AreEqual(SpaceElevatorConnectResult.Connected, service.Connect(first));

            var detail = ReadDetail(other);
            Assert.AreEqual(150, detail.CablePoolAmount);
            Assert.AreEqual(200, detail.RequiredCableCount);
            Assert.AreEqual(SpaceElevatorBaseStatus.InsufficientCable, detail.Status);
            Assert.AreEqual(200, ReadDetail(first).RequiredCableCount);
        }

        [Test]
        public void 撤去は先に建てた拠点でも最後の1基分を返し残りの本数を下げる()
        {
            CreateServer();
            var service = ServerContext.GetService<SpaceElevatorConnectionService>();
            var pool = ServerContext.GetService<SpaceElevatorCablePool>();
            var first = PlaceBase(new Vector3Int(0, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            var second = PlaceBase(new Vector3Int(10, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            LaunchCables(300);
            service.Connect(first);
            service.Connect(second);
            Assert.AreEqual(0, pool.Amount);

            // 100本で建てた1基目を撤去しても、最後の1基分の200本が戻る
            // Removing the first base (bought for 100) still refunds the last base's 200
            Assert.IsTrue(service.CanRemove(first));
            ServerContext.WorldBlockDatastore.RemoveBlock(new Vector3Int(0, 0, 0), BlockRemoveReason.ManualRemove);
            Assert.AreEqual(200, pool.Amount);
            var detail = ReadDetail(second);
            Assert.AreEqual(200, detail.RequiredCableCount);
        }

        [Test]
        public void ロード後は接続済みの数で次の本数を出す()
        {
            var (_, provider) = CreateServer();
            var service = ServerContext.GetService<SpaceElevatorConnectionService>();
            LaunchCables(300);
            service.Connect(PlaceBase(new Vector3Int(0, 0, 0), ForUnitTestItemId.TestElevatorSatellite));
            service.Connect(PlaceBase(new Vector3Int(10, 0, 0), ForUnitTestItemId.TestElevatorSatellite));
            PlaceBase(new Vector3Int(20, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            var json = provider.GetService<AssembleSaveJsonText>().AssembleSaveJson();

            // 未接続の拠点がセーブ上で先に置かれても、全拠点が置かれた後の接続数で出す
            // Even if the unconnected base is placed first on load, it reflects the count after all bases are placed
            var (_, loadedProvider) = CreateServer();
            ((WorldLoaderFromJson)loadedProvider.GetService<IWorldSaveDataLoader>()).Load(json);
            foreach (var position in new[] { new Vector3Int(0, 0, 0), new Vector3Int(10, 0, 0), new Vector3Int(20, 0, 0) })
            {
                Assert.AreEqual(400, ReadDetail(ServerContext.WorldBlockDatastore.GetBlock(position)).RequiredCableCount);
            }
        }

        [Test]
        public void 本数の計算は倍率1で一定でlongを超えると頭打ちになる()
        {
            Assert.AreEqual(100, new SpaceElevatorCableCost(100, 1).ForConnectedCount(50));
            Assert.AreEqual(10000L * 1024, new SpaceElevatorCableCost(10000, 2).ForConnectedCount(10));
            Assert.AreEqual(long.MaxValue, new SpaceElevatorCableCost(10000, 2).ForConnectedCount(100));
        }
    }
}
