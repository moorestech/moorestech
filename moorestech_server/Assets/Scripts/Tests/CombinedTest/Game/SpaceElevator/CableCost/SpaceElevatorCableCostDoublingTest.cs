using Game.Block.Blocks.SpaceElevator;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SpaceElevator;
using Game.SpaceElevator.Save;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tests.Module.TestMod;
using System.Collections.Generic;
using UniRx;
using UnityEngine;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorTestUtil;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorConnectionTest;

namespace Tests.CombinedTest.Game.SpaceElevator.CableCost
{
    // 接続本数が倍々に増える（ADR 0110）
    // The connection cost doubles per connected base (ADR 0110)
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

            // 1本不足は拒否、ちょうどで接続
            // One short is refused, exact amount connects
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
        public void 接続と撤去の途中の食い違った状態を他の拠点へ配らない()
        {
            // 残量だけ新しく本数が古い状態（150本で100本要る＝接続可）が一度でも届けば誤り
            // Any state with a new amount but a stale cost (150 pool, 100 needed = connectable) is wrong
            CreateServer();
            var service = ServerContext.GetService<SpaceElevatorConnectionService>();
            var first = PlaceBase(new Vector3Int(0, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            var other = PlaceBase(new Vector3Int(10, 0, 0), ForUnitTestItemId.TestElevatorSatellite);
            LaunchCables(250);
            var pushed = new List<SpaceElevatorBaseStateDetail>();
            using var subscription = other.GetComponent<SpaceElevatorClimberComponent>().OnChangeBlockState.Subscribe(_ => pushed.Add(ReadDetail(other)));
            var pushedToConnected = new List<SpaceElevatorBaseStateDetail>();
            using var connectedSubscription = first.GetComponent<SpaceElevatorClimberComponent>().OnChangeBlockState.Subscribe(_ => pushedToConnected.Add(ReadDetail(first)));

            Assert.AreEqual(SpaceElevatorConnectResult.Connected, service.Connect(first));
            connectedSubscription.Dispose();

            // 接続した拠点自身にも、接続済み・150/200 の確定状態1回だけが届く
            // The connected base itself also receives only the settled connected 150/200 state once
            Assert.AreEqual(1, pushedToConnected.Count);
            Assert.IsTrue(pushedToConnected[0].IsConnected);
            Assert.AreEqual((150, 200L), (pushedToConnected[0].CablePoolAmount, pushedToConnected[0].RequiredCableCount));
            ServerContext.WorldBlockDatastore.RemoveBlock(new Vector3Int(0, 0, 0), BlockRemoveReason.ManualRemove);

            // 接続後の150/200と、撤去後の250/100の2回だけが届く
            // Only the post-connect 150/200 and the post-removal 250/100 arrive
            Assert.AreEqual(2, pushed.Count);
            Assert.AreEqual((150, 200L), (pushed[0].CablePoolAmount, pushed[0].RequiredCableCount));
            Assert.AreEqual(SpaceElevatorBaseStatus.InsufficientCable, pushed[0].Status);
            Assert.AreEqual((250, 100L), (pushed[1].CablePoolAmount, pushed[1].RequiredCableCount));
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
