using System;
using System.Collections;
using System.Collections.Generic;
using Client.Game.InGame.BeltTransport;
using Client.Game.InGame.BeltTransport.Statistics;
using Client.Tests.BeltTransport;
using Client.Tests.Common;
using Client.Tests.Ui.State.BlockInventory.Family;
using Client.Tests.Ui.State.BlockInventory.PanelModel;
using Client.Tests.Ui.State.BlockInventory.Special.Cargo;
using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Gear;
using Client.Ui.State.BlockInventory.Panel;
using Client.Ui.State.BlockInventory.Special;
using Client.Ui.State.Items;
using Core.Master;
using Core.Update;
using Game.Block.Interface;
using Game.Gear.Sync.Replica;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot.Loop;
using Server.Event;
using Tests.CombinedTest.Server.PacketTest.Event;
using Tests.Module.TestMod;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Client.Tests.GearNetwork
{
    // 本物のサーバーのイベントを「その tick の差分 → 作り直し後の全量」の実順序で受信口から流し、メインスレッドの配送を待って、開いている歯車の画面が作り直しの tick に 0 を出さないか
    // Feeds real server events through the receive ports in the real "that tick's diff, then the rebuilt full state" order, waits for the main-thread dispatch, and checks the open gear screen never shows 0 on a rebuilt tick
    public class GearReplicaUiOnRebuiltTickTest
    {
        private const int PlayerId = 1;
        private const int TickCount = 8;
        private const int FirstRebuildIteration = 3;
        private const int RebuildIterationCount = 3;
        private const int DispatchWaitFrames = 30;

        // 失敗で途中終了しても後片付けが走るよう、テストの外に持つ
        // Held outside the test so cleanup still runs when a failure ends it early
        private TrackedBlockHarness _harness;

        [TearDown]
        public void TearDown()
        {
            _harness?.Dispose();
            _harness = null;
        }

        [UnityTest]
        public IEnumerator 網の作り直しが続くtickも開いている歯車の画面は計算済みの回転数を出す()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());

            // 発電機のブロックを開いた特殊族の画面を、本物の読み手(メインスレッドへ回す通知)で組む
            // Build the special screen opened on the generator block with the production reader (notifications deferred to the main thread)
            _harness = new TrackedBlockHarness();
            var master = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.SimpleGearGenerator);
            var block = _harness.CreateBlock(Vector3Int.zero, master);
            TestReflection.SetField(block, "<BlockInstanceId>k__BackingField", generator.BlockInstanceId);
            var panel = BlockInventoryTestPanels.OpenBlock(master.BlockType, master.BlockScreen, master.BlockGuid, ForUnitTestModBlockId.SimpleGearGenerator, block.BlockInstanceId, Vector3Int.zero, Array.Empty<SlotItem>(), BlockInventoryPanelError.None);
            var reader = new GearNetworkReplicaReader(rig.GearCache);
            var model = new SpecialBlockDetailModel(new FakePanelSource(new ReactiveProperty<BlockInventoryPanelState>(panel)), _harness.Tracker, new BlockNetworkInfoCache(), new BeltTransportClientCache(new BeltSegmentExitStatisticsTable()), new FakeUnlockedOrbitalCargoSource(), reader);
            model.Initialize();
            _harness.Track(block);

            // 画面に出た歯車の回転数と、配送された通知の数を記録する
            // Record each gear rpm the screen shows and how many notifications were dispatched
            var shownRpms = new List<double>();
            var dispatched = 0;
            using var shownSubscription = model.Current.Subscribe(detail =>
            {
                if (detail.TryGetGear(out var gear)) shownRpms.Add(gear.CurrentRpm);
            });
            using var dispatchSubscription = reader.OnReplicaChanged.Subscribe(_ => dispatched++);

            var rawZeroOnRebuiltTicks = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                // 3 tick 続けてシャフトを撤去・置き直し・撤去し、網を作り直す
                // Remove, re-place and remove the shaft on three consecutive ticks, rebuilding the networks
                var rebuilds = i >= FirstRebuildIteration && i < FirstRebuildIteration + RebuildIterationCount;
                if (rebuilds) Assert.IsTrue(actionQueue.TryEnqueue(new ToggleShaftAtTickEnd((i - FirstRebuildIteration) % 2 == 0)), "shaft change queued for the tick end");
                var dispatchedBefore = dispatched;
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) rig.Receive(eventMessagePack);
                rig.FlushLikeTheSimulator();

                // 作り直しの tick は、流し終えた時点の複製そのものは計算前(回転数0)。この危険が実際に起きていることを確かめる
                // On a rebuilt tick the flushed replica itself is uncomputed (rpm 0); confirm the hazard actually occurs
                if (rebuilds && RawRpm(rig, generator.BlockInstanceId) == 0f) rawZeroOnRebuiltTicks++;

                // メインスレッドの配送(エディタの更新)を待つ
                // Wait for the main-thread dispatch (the editor update)
                for (var frame = 0; frame < DispatchWaitFrames && dispatched == dispatchedBefore; frame++) yield return null;
                Assert.Greater(dispatched, dispatchedBefore, $"notification dispatched on iteration {i}");
                Assert.IsTrue(model.Current.Value.TryGetGear(out var shown), $"gear row shown on iteration {i}");
                Assert.Greater(shown.CurrentRpm, 0d, $"gear rpm shown on iteration {i}");
            }

            // 最後のtickの残りの通知(作り直しの全量の分)も配送させてから、表示の記録を検査する
            // Let the last tick's remaining notifications (from the rebuilt full state) dispatch before checking the shown values
            for (var frame = 0; frame < DispatchWaitFrames; frame++) yield return null;

            Assert.AreEqual(RebuildIterationCount, rig.GearRebuiltFullStatesReceived, "one rebuilt full state per shaft change");
            Assert.AreEqual(RebuildIterationCount, rawZeroOnRebuiltTicks, "the flushed replica was uncomputed on every rebuilt tick");
            CollectionAssert.IsNotEmpty(shownRpms);
            CollectionAssert.DoesNotContain(shownRpms, 0d, "the screen never showed the uncomputed 0");
        }

        // 表示用の読み口を通さず、流し終えた複製そのものから読む
        // Reads straight from the flushed replica, bypassing the display read port
        private static float RawRpm(TickSyncClientRig rig, BlockInstanceId blockInstanceId)
        {
            var graph = TestReflection.GetField<GearNetworkReplica>(rig.GearCache, "_replica").Graph;
            Assert.IsTrue(graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var index));
            return graph.ReadGear(index).CurrentRpm;
        }
    }
}
