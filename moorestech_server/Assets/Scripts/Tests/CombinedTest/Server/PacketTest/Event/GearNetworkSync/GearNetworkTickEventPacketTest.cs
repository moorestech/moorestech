using System.Collections.Generic;
using System.Linq;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Train.Unit;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot.Loop;
using Server.Event;
using Server.Event.EventReceive;
using Server.Event.EventReceive.GearNetworkSync;
using Server.Util.MessagePack;
using Tests.CombinedTest.Server.PacketTest.Event.BeltTransportSync;
using Tests.Util;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 歯車の差分が毎tick1件・連番の欠番なしで送られ、tick末尾で作り直したtickは差分の後・ハッシュの前に全量が続き、イベントだけで進む複製がサーバーと列車束のハッシュに一致するか
    // Whether per-tick gear diffs go out once per tick with gapless sequence ids, a tick rebuilt at its end follows the diff with a full state before the hash, and a replica driven only by events matches the server and the train bundle hashes
    public class GearNetworkTickEventPacketTest
    {
        private const int PlayerId = 1;
        private const int TickCount = 60;

        // 12回目: 発電機を止める / 20回目: 発電機を再開 / 24回目: シャフト撤去(作り直し) / 41回目: シャフトを置き直す(作り直し)
        // Iteration 12 stops the generator, 20 restarts it, 24 removes the shaft (rebuild), 41 re-places it (rebuild)
        private const int StopIteration = 12;
        private const int RestartIteration = 20;
        private const int RemoveIteration = 24;
        private const int ReplaceIteration = 41;

        [Test]
        public void EveryTickSendsOneGearDiffWithGaplessSequenceIdsAndRebuiltFullStateBeforeHash()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();
            var sink = EventTestUtil.RegisterCaptureSink(serviceProvider, PlayerId);

            var sequenceIdsByTick = new Dictionary<uint, List<uint>>();
            var expectedRebuiltTicks = new List<uint>();
            var rebuiltTicks = new List<uint>();
            var diffsWithGeneratorOutputs = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                DriveIteration(i, generator, trainUpdateService, actionQueue, expectedRebuiltTicks);
                GameUpdater.UpdateOneTick();
                var tick = trainUpdateService.GetCurrentTick() - 1;
                var events = sink.TakeAll();
                BeltSyncPacketTestUtil.CollectSequenceIds(events, sequenceIdsByTick);

                // 毎tick差分が1件、そのtickの番号で届く。作り直したtickだけ、その後に作り直し後の全量が続く
                // Each tick carries exactly one diff stamped with that tick; only a rebuilt tick follows it with the rebuilt full state
                var gearEvents = events.Where(IsGearTickEvent).ToList();
                Assert.AreEqual(GearNetworkTickEventPacket.TickDiffEventTag, gearEvents[0].Tag, $"diff first at tick {tick}");
                if (gearEvents.Count == 2)
                {
                    Assert.AreEqual(GearNetworkTickEventPacket.RebuiltFullStateEventTag, gearEvents[1].Tag, $"full state after the diff at tick {tick}");
                    var full = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(gearEvents[1].Payload);
                    Assert.AreEqual(tick, full.ServerTick, "rebuilt full state tick");
                    Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(full.ToFullState(), out var rebuilt), "rebuilt full state assembles");
                    Assert.AreEqual(ServerHash(), HashOf(rebuilt), "rebuilt full state equals the server");
                    rebuiltTicks.Add(tick);
                }
                else Assert.AreEqual(1, gearEvents.Count, $"gear events at tick {tick}");
                var diffMessage = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(gearEvents[0].Payload);
                Assert.AreEqual(tick, diffMessage.ServerTick, "diff tick");
                if (0 < diffMessage.GeneratorGearIndices.Length) diffsWithGeneratorOutputs++;
            }

            CollectionAssert.AreEqual(expectedRebuiltTicks, rebuiltTicks, "rebuilt ticks");
            Assert.AreEqual(2, diffsWithGeneratorOutputs, "the stop and the restart are each sent once");

            // 各tickは列車のdiff・ベルト差分・流体差分・歯車差分・列車のhashの5つ。シャフトの増減は歯車網だけを作り直すので、作り直したtickは歯車の全量だけを足した6つ
            // Each tick holds five ids (train diff, belt diff, fluid diff, gear diff, train hash); adding or removing the shaft rebuilds only the gear networks, so a rebuilt tick holds six with only the gear full state
            Assert.AreEqual(TickCount - 1, BeltSyncPacketTestUtil.AssertNoSequenceGaps(sequenceIdsByTick, rebuiltTicks, 1), "fully observed ticks");
        }

        [Test]
        public void ReplicaDrivenOnlyByEventsMatchesServerAndBundleGearHashes()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();

            // 登録時のpushを捨てずに受け、5件目の歯車全量から複製を組む
            // Keep the registration push and assemble the replica from the fifth event, the gear full state
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var initial = sink.TakeAll();
            Assert.AreEqual(5, initial.Count, "initial pushes");
            Assert.AreEqual(GearNetworkFullSnapshotEventPacket.EventTag, initial[4].Tag);
            var snapshot = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(initial[4].Payload);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(snapshot.ToFullState(), out var replica));
            // 登録時の全量は直前のtickを終えた状態。水位のtickは次に回るtickなので、複製のハッシュはその1つ前に対応する
            // The registration full state is the state after the previous tick; its watermark tick is the one about to run, so the replica hash belongs to the tick before
            var replicaHashByTick = new Dictionary<uint, uint> { [snapshot.ServerTick - 1] = HashOf(replica) };

            var expectedRebuiltTicks = new List<uint>();
            var rebuilds = 0;
            var realHashesChecked = 0;
            var dummyHashesChecked = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                DriveIteration(i, generator, trainUpdateService, actionQueue, expectedRebuiltTicks);
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) Apply(eventMessagePack);

                var tick = trainUpdateService.GetCurrentTick() - 1;
                Assert.IsTrue(replicaHashByTick.ContainsKey(tick), $"replica advanced to tick {tick}");
                Assert.AreEqual(ServerHash(), replicaHashByTick[tick], $"replica hash at tick {tick}");
            }

            Assert.AreEqual(expectedRebuiltTicks.Count, rebuilds, "replica re-assembled once per rebuild");
            Assert.Greater(realHashesChecked, 0, "real gear hashes compared");
            Assert.Greater(dummyHashesChecked, 0, "dummy gear hashes compared");

            #region Internal

            void Apply(EventMessagePack eventMessagePack)
            {
                if (eventMessagePack.Tag == TrainUnitTickDiffBundleEventPacket.EventTag) CheckBundleHash(MessagePackSerializer.Deserialize<TrainUnitTickDiffBundleMessagePack>(eventMessagePack.Payload));
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.TickDiffEventTag) ApplyDiff(MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(eventMessagePack.Payload));
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag) Reassemble(MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(eventMessagePack.Payload));
            }

            // 束はtick n-1の歯車ハッシュを載せる。間引きtickはダミー、本物は複製がtick n-1を処理した直後のハッシュと一致する
            // A bundle carries the gear hash of tick n-1; a skipped tick is the dummy, a real one equals the replica hash right after it processed tick n-1
            void CheckBundleHash(TrainUnitTickDiffBundleMessagePack bundle)
            {
                var hashTick = bundle.ServerTick - 1;
                if (!TrainUpdateService.IsHashBroadcastTick(hashTick))
                {
                    Assert.AreEqual(uint.MaxValue, bundle.GearNetworkHash, $"dummy gear hash for tick {hashTick}");
                    dummyHashesChecked++;
                    return;
                }
                Assert.IsTrue(replicaHashByTick.ContainsKey(hashTick), $"replica processed tick {hashTick} before its hash bundle");
                Assert.AreEqual(replicaHashByTick[hashTick], bundle.GearNetworkHash, $"gear hash for tick {hashTick}");
                realHashesChecked++;
            }

            void ApplyDiff(GearNetworkTickDiffMessagePack message)
            {
                Assert.IsTrue(replica.Tick(message.ToDiff()), $"replica consistent at tick {message.ServerTick}");
                replicaHashByTick[message.ServerTick] = HashOf(replica);
            }

            void Reassemble(GearNetworkFullStateMessagePack message)
            {
                Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(message.ToFullState(), out replica), "rebuilt full state assembles");
                replicaHashByTick[message.ServerTick] = HashOf(replica);
                rebuilds++;
            }

            #endregion
        }

        // 場面を進める: 発電機の停止・再開(入力の差分)と、シャフトの撤去・置き直し(作り直し)
        // Drives the scenario: stopping and restarting the generator (input diffs) and removing and re-placing the shaft (rebuilds)
        private static void DriveIteration(int iteration, SimpleGearGeneratorComponent generator, TrainUpdateService trainUpdateService, ServerThreadActionQueue actionQueue, List<uint> expectedRebuiltTicks)
        {
            if (iteration == StopIteration) generator.SetGenerateRpm(0f);
            if (iteration == RestartIteration) generator.SetGenerateRpm(10f);
            if (iteration != RemoveIteration && iteration != ReplaceIteration) return;
            Assert.IsTrue(actionQueue.TryEnqueue(new ToggleShaftAtTickEnd(iteration == RemoveIteration)), "shaft change queued for the tick end");
            expectedRebuiltTicks.Add(trainUpdateService.GetCurrentTick());
        }
    }
}
