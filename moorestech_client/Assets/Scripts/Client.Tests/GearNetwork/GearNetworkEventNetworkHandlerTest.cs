using System.Collections.Generic;
using Client.Tests.BeltTransport;
using Core.Update;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using Game.Train.Unit;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot.Loop;
using Server.Event;
using Tests.CombinedTest.Server.PacketTest.Event;
using Tests.Util;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Client.Tests.GearNetwork
{
    // サーバーが送った途中参加の全量・毎tickの差分・作り直しの全量を、クライアントの受信口から列車の順序待ちキューへ通して流し、歯車の複製がサーバーと一致し、検証器が列車束の歯車ハッシュを通すか
    // Whether the server's join-time full state, per-tick diffs and rebuilt full states, fed through the client receive port into the train's ordered buffer, keep the gear replica equal to the server and pass the verifier against the gear hash on the train bundle
    public class GearNetworkEventNetworkHandlerTest
    {
        private const int PlayerId = 1;
        private const int TickCount = 60;
        private const int StopIteration = 12;
        private const int RestartIteration = 20;
        private const int RemoveIteration = 24;
        private const int ReplaceIteration = 41;

        [Test]
        public void ReplicaFedThroughTheOrderedBufferMatchesServerAndPassesTheVerifier()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);

            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());
            Assert.AreEqual(ServerHash(), rig.GearCache.ComputeCurrentHash(), "replica hash right after the join-time full state");

            var rebuilds = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                if (i == StopIteration) generator.SetGenerateRpm(0f);
                if (i == RestartIteration) generator.SetGenerateRpm(10f);
                if (i == RemoveIteration || i == ReplaceIteration)
                {
                    Assert.IsTrue(actionQueue.TryEnqueue(new ToggleShaftAtTickEnd(i == RemoveIteration)), "shaft change queued for the tick end");
                    rebuilds++;
                }
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) rig.Receive(eventMessagePack);
                rig.FlushLikeTheSimulator();

                // 毎tick、前tickのハッシュを検証器が通し、歯車の連番まで流れた複製はサーバーと同じ状態
                // Every tick the verifier passes the previous tick's hash, and once flushed up to the gear's sequence id the replica equals the server
                var tick = trainUpdateService.GetCurrentTick() - 1;
                Assert.AreEqual(tick, rig.TickState.GetTick(), $"client reached tick {tick}");
                Assert.AreEqual(ServerHash(), rig.GearCache.ComputeCurrentHash(), $"replica hash at tick {tick}");
            }

            Assert.AreEqual(rebuilds, rig.GearRebuiltFullStatesReceived, "one rebuilt full state per shaft change");
            Assert.AreEqual(TickCount, rig.TrainDiffsFlushed, "train diffs flushed once per tick");
            Assert.IsFalse(rig.TickState.IsPermanentlyWaiting, "no stop");
            Assert.AreEqual(TickCount, rig.GearCache.ReplicaTickVersion, "the replica computed once per tick");
        }

        [Test]
        public void ReplicaOneTickAheadFailsTheNextRealHash()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());

            // 本物のハッシュを持つtickまで進め、そのハッシュが届く前に歯車の複製だけへサーバーに無い入力(発電機の停止)を入れて1tick余分に進める
            // Advance to a tick that carries a real hash and, before that hash arrives, feed the gear replica alone an input the server never had (the generator stopping) for one extra tick
            while (!TrainUpdateService.IsHashBroadcastTick(rig.TickState.GetTick())) AdvanceServerOneTick();
            var stoppedAtTick = rig.TickState.GetTick();
            Assert.IsTrue(rig.GearCache.Replica.Graph.TryGetGearIndex(generator.BlockInstanceId.AsPrimitive(), out var generatorIndex));
            var forged = new GearTickDiff();
            forged.AddGeneratorOutput(generatorIndex, 0f, 0f);
            Assert.IsTrue(rig.GearCache.ApplyTickDiff(forged), "the extra tick itself is consistent");

            // 次tickに届く歯車ハッシュで不一致になり、列車tickは止まる
            // The gear hash arriving next tick mismatches and the train tick stops advancing
            AdvanceServerOneTick();
            AdvanceServerOneTick();
            Assert.AreEqual(stoppedAtTick, rig.TickState.GetTick(), "client tick no longer advances");

            #region Internal

            void AdvanceServerOneTick()
            {
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) rig.Receive(eventMessagePack);
                rig.FlushLikeTheSimulator();
            }

            #endregion
        }

        [Test]
        public void RebuiltFullStateThatContradictsItselfStopsTheClient()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());

            // 網の数が接続と合わない全量は複製を差し替えず false を返す(順序待ちのイベントはこれを受けて恒久停止に入る)
            // A full state whose network count disagrees with its connections leaves the replica untouched and returns false (the buffered event then enters the permanent stop)
            var before = rig.GearCache.Replica;
            var captured = CaptureServer();
            var broken = new GearNetworkFullState(captured.Gears, captured.ConnectionStarts, captured.ConnectionTargets, captured.ConnectionIsReverse, new GearNetworkSnapshot[1]);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("full state carries 1 networks"));
            Assert.IsFalse(rig.GearCache.ApplyFullState(broken));
            Assert.AreSame(before, rig.GearCache.Replica);
        }
    }
}
