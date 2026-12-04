using System.Linq;
using Core.Update;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Train.Unit;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Event;
using Server.Event.EventReceive.GearNetworkSync;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 接続登録時に歯車の全量がその接続にだけ1件届き、連番を消費しないか
    // Whether registration pushes exactly one gear full state to that connection only, consuming no sequence id
    public class GearNetworkFullSnapshotEventPacketTest
    {
        private const int OtherPlayerId = 1;
        private const int JoiningPlayerId = 2;

        [Test]
        public void RegistrationPushesOneCurrentGearSnapshotToThatPlayerOnly()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);

            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(JoiningPlayerId, sink);

            var snapshots = sink.Events.Where(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag).ToList();
            Assert.AreEqual(1, snapshots.Count, "gear snapshots pushed to the joining player");
            var message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(snapshots[0].Payload);
            Assert.AreEqual(6, message.GearBlockInstanceIds.Length, "all six gears of the world are in the snapshot");
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(message.ToFullState(), out var replica));
            Assert.AreEqual(ServerHash(), HashOf(replica), "the snapshot equals the server");
            Assert.AreEqual(trainUpdateService.GetCurrentTick(), message.ServerTick, "server tick");
            Assert.AreEqual(trainUpdateService.GetCurrentTickSequenceId(), message.TickSequenceId, "watermark");
            Assert.IsFalse(other.Events.Any(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag), "other players get no snapshot");
        }

        [Test]
        public void RegistrationPushDoesNotConsumeSequenceId()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();

            // tickの境界では連番は0に戻っている。登録pushはそれを進めず、次tickの番号付け(列車diff=1・ベルト=2・流体=3・歯車=4)もずれない
            // At the tick boundary the counter is back at 0; the registration push does not advance it, and the next tick's numbering (train diff 1, belt 2, fluid 3, gear 4) is unshifted
            Assert.AreEqual(0u, trainUpdateService.GetCurrentTickSequenceId(), "no id issued at the boundary");
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(JoiningPlayerId, sink);

            Assert.AreEqual(1, sink.Events.Count(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag), "gear snapshot pushed");
            Assert.AreEqual(0u, trainUpdateService.GetCurrentTickSequenceId(), "sequence id after the push");
            sink.TakeAll();
            GameUpdater.UpdateOneTick();
            var gearEvent = sink.Events.Single(IsGearTickEvent);
            Assert.AreEqual(GearNetworkTickEventPacket.TickDiffEventTag, gearEvent.Tag, "a non-rebuilding tick sends only the diff");
            Assert.AreEqual(4u, MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(gearEvent.Payload).TickSequenceId, "gear diff takes sequence id 4");
        }
    }
}
