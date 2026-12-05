using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Core.Update;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.Orbit;
using Game.SpaceElevator;
using Game.SpaceElevator.Save;
using Server.Boot.Loop.PacketProcessing;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Tests.CombinedTest.Game.SpaceElevator;
using Tests.Module.TestMod;
using Tests.Util;
using Tests.Util.Rocket;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Game.RocketLaunchPad.Regression
{
    public class RocketLaunchPadArrivalWaitAfterAscentTest
    {
        [Test]
        public void ArrivalWaitsAfterAscentWhileCablePoolIsFullAndResumesWhenFreed()
        {
            SpaceElevatorTestUtil.CreateServer();
            var pool = ServerContext.GetService<SpaceElevatorCablePool>();
            var pad = Prepare();
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            var arrivalCount = 0;
            using var sub = ServerContext.GetService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ => arrivalCount++);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 5));

            // 上昇中に容量を塞ぐと、上昇し終えた時点で到着せず待つ。クライアントへ流れた最後の進捗も記録する
            // Filling the pool during ascent makes arrival wait once the ascent ends; also record the last progress pushed to clients
            var pushedProgress = new List<float>();
            using var progressSub = processor.OnChangeBlockState.Subscribe(_ => pushedProgress.Add(RocketLaunchPadTestUtil.ReadState(processor).Progress));
            pool.Restore(new SpaceElevatorCablePoolSaveData { CableCount = int.MaxValue });
            LogAssert.Expect(LogType.Warning, new Regex("ケーブルプールの容量不足"));
            Assert.IsFalse(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000));
            var state = RocketLaunchPadTestUtil.ReadState(processor);
            Assert.AreEqual(RocketLaunchPadPhase.Launching, state.Phase);
            Assert.AreEqual(RocketLaunchPadWaitReason.OutputFull, state.WaitReason);
            Assert.AreEqual(0, arrivalCount);
            Assert.AreEqual(1, processor.GetRefundItems().Count);
            // 到着待ちは上昇し終えた扱いで進捗1・今の便の積荷を出し、進捗が動かないので毎tickの通知を止める
            // The arrival wait counts as ascent finished: progress 1 with the current flight's cargo, and no per-tick publish
            Assert.AreEqual(1f, state.Progress);
            Assert.AreEqual(1f, pushedProgress.Last());
            Assert.AreEqual(ForUnitTestItemId.TestElevatorCable, state.LoadedCargoItemId);
            Assert.AreEqual(0, CountStatePublishes(processor, 10));

            // 拠点接続でプールが減ると再評価され到着する
            // Connecting a base shrinks the pool, which re-evaluates the wait and lets the arrival through
            var connect = new ConnectEntry(SpaceElevatorTestUtil.PlaceBase(new Vector3Int(20, 0, 0), ForUnitTestItemId.TestElevatorSatellite));
            ServerContext.GetService<TickEndPacketQueue>().Enqueue(connect);
            GameUpdater.UpdateOneTick();
            Assert.AreEqual(SpaceElevatorConnectResult.Connected, connect.Result);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 5));
            Assert.AreEqual(1, arrivalCount);
        }

        [Test]
        public void InventoryInvalidatedDuringArrivalSurvivesUntilNextAdvance()
        {
            SpaceElevatorTestUtil.CreateServer();
            var pad = Prepare();
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            var inventory = pad.GetComponent<IOpenableBlockInventoryComponent>();
            using var sub = ServerContext.GetService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ =>
            {
                Assert.AreEqual(RocketLaunchPadPhase.Launching, RocketLaunchPadTestUtil.ReadState(processor).Phase);
                inventory.InsertItem(ForUnitTestItemId.RocketFuelId, 1);
            });
            processor.Update();

            // 上昇し終えて到着するまで進める
            // Advance until the ascent ends and arrival happens
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000));

            // 通知中に増えた世代の保持を検証
            // Observe that normal completion did not consume an inventory change made during notification
            var sequence = Field(processor, "_sequence");
            Assert.AreNotEqual(Field(sequence, "_waitGeneration"), Field(sequence, "_processedWaitGeneration"));
            var nextGeneration = Field(sequence, "_waitGeneration");
            processor.Update();
            Assert.AreEqual(nextGeneration, Field(sequence, "_processedWaitGeneration"));

            #region Internal
            object Field(object target, string name) => target.GetType().GetField(name,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(target);
            #endregion
        }

        [Test]
        public void 到着待ちは残り0で保存され別DIで読んでも出力口が空けば到着する()
        {
            var (_, services) = SpaceElevatorTestUtil.CreateServer();
            ServerContext.GetService<RocketLaunchHistory>().RecordLaunch();
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 60));

            // 上昇中に出力口を埋め、上昇し終えて到着待ちになった実ワールドを保存する
            // Fill the outputs during ascent and save the real world once it waits for arrival after the ascent
            RocketLaunchPadTestUtil.FillOutputSlots(pad, 100);
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            for (var i = 0; i < 2000 && RocketLaunchPadTestUtil.ReadState(processor).WaitReason != RocketLaunchPadWaitReason.OutputFull; i++) GameUpdater.RunFrames(1);
            Assert.AreEqual(RocketLaunchPadPhase.Launching, RocketLaunchPadTestUtil.ReadState(processor).Phase);
            var saved = RocketLaunchPadSaveTestUtil.State(JObject.Parse(SaveLoadJsonTestHelper.AssembleSaveJson(services)));
            Assert.AreEqual((int)RocketLaunchPadPhase.Launching, saved["phase"].Value<int>());
            Assert.AreEqual(0d, saved["remainingSeconds"].Value<double>());
            Assert.AreEqual(1, saved["cargoPayload"]["count"].Value<int>());

            // 別DIで読んでも到着待ちのまま、進捗1・今の便の積荷を出し、通知も止まっている
            // Loaded in another DI it still waits for arrival with progress 1 and the current cargo, without publishing
            var loaded = RocketLaunchPadSaveTestUtil.Load((JObject)saved.Root);
            var loadedProcessor = loaded.GetComponent<RocketLaunchPadProcessorComponent>();
            var arrivals = 0;
            using var sub = ServerContext.GetService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ => arrivals++);
            GameUpdater.RunFrames(3);
            var state = RocketLaunchPadTestUtil.ReadState(loadedProcessor);
            Assert.AreEqual(RocketLaunchPadPhase.Launching, state.Phase);
            Assert.AreEqual(RocketLaunchPadWaitReason.OutputFull, state.WaitReason);
            Assert.AreEqual(1f, state.Progress);
            Assert.AreEqual(ForUnitTestItemId.SatellitePayloadId, state.LoadedCargoItemId);
            Assert.AreEqual(0, CountStatePublishes(loadedProcessor, 5));
            Assert.AreEqual(0, arrivals);

            // 出力口が空くと次のtickで到着し、成果が出て待機へ戻る
            // Once the outputs are freed it arrives on the next tick, outputs appear, and it returns to idle
            RocketLaunchPadSaveTestUtil.ClearOutputs(loaded);
            GameUpdater.RunFrames(1);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loadedProcessor).Phase);
            Assert.AreEqual(1, arrivals);
            Assert.Less(0, RocketLaunchPadSaveTestUtil.Capture(loaded).OutputItems.Sum(item => item.Count));
        }

        // 指定tickだけ回し、その間の状態通知の回数を返す
        // Run the given ticks and return how many state publishes happened
        private static int CountStatePublishes(RocketLaunchPadProcessorComponent processor, uint ticks)
        {
            var count = 0;
            using var sub = processor.OnChangeBlockState.Subscribe(_ => count++);
            GameUpdater.RunFrames(ticks);
            return count;
        }

        private sealed class ConnectEntry : ITickEndPacketEntry
        {
            private readonly IBlock _block;
            public SpaceElevatorConnectResult Result { get; private set; }
            public ConnectEntry(IBlock block) { _block = block; }
            public void Process() { Result = ServerContext.GetService<SpaceElevatorConnectionService>().Connect(_block); }
        }

        private static IBlock Prepare()
        {
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.TestElevatorCable, 50);
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.AwaitingBuildCommand, 5));
            Assert.AreEqual(RocketLaunchPadCommandResult.Accepted, processor.RequestBuild());
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.AwaitingLaunchCommand, 40));
            Assert.AreEqual(RocketLaunchPadCommandResult.Accepted, processor.RequestLaunch());
            return pad;
        }
    }
}
