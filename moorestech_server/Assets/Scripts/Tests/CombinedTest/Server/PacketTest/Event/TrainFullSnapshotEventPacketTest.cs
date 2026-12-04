using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Event.EventReceive.BeltTransportSync;
using Server.Event.EventReceive.FluidNetworkSync;
using Server.Event.EventReceive.GearNetworkSync;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Tests.Module.TestMod;
using Game.Train.Unit;
using Microsoft.Extensions.DependencyInjection;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    public class TrainFullSnapshotEventPacketTest
    {
        // handshake処理中にrail→trainの順でfull snapshotがpushされることを確認
        // Handshake pushes rail then train full snapshots, in that order, before the response returns
        [Test]
        public void HandshakePushesRailThenTrainSnapshotBeforeResponse()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));

            var sink = new CapturedEventSink();
            var context = new PacketResponseContext(sink);

            var handshake = MessagePackSerializer.Serialize(new InitialHandshakeProtocol.RequestInitialHandshakeMessagePack("steam:1"));
            var response = packetResponse.GetPacketResponse(handshake, context);

            // GetPacketResponseが返った時点でsinkに全snapshot(レール・列車・ベルト・流体・歯車)が積まれている＝応答より先にワイヤへ載る
            // Every snapshot (rail, train, belt, fluid, gear) is already in the sink when the response returns, so they precede it on the wire
            Assert.IsTrue(0 < response.Count);
            Assert.AreEqual(5, sink.Events.Count);
            Assert.AreEqual(TrainFullSnapshotEventPacket.RailGraphFullSnapshotEventTag, sink.Events[0].Tag);
            Assert.AreEqual(TrainFullSnapshotEventPacket.TrainUnitFullSnapshotEventTag, sink.Events[1].Tag);
            Assert.AreEqual(BeltTransportFullSnapshotEventPacket.EventTag, sink.Events[2].Tag);
            Assert.AreEqual(FluidNetworkFullSnapshotEventPacket.EventTag, sink.Events[3].Tag);
            Assert.AreEqual(GearNetworkFullSnapshotEventPacket.EventTag, sink.Events[4].Tag);
        }

        // snapshot pushがtickSequenceIdを新規消費しないことを確認（seq穴の防止）
        // Snapshot push must not consume a new tick sequence id (no gaps for other clients)
        [Test]
        public void SnapshotPushDoesNotConsumeTickSequenceId()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();

            var before = trainUpdateService.GetCurrentTickSequenceId();

            var context = new PacketResponseContext(new CapturedEventSink());
            var handshake = MessagePackSerializer.Serialize(new InitialHandshakeProtocol.RequestInitialHandshakeMessagePack("steam:1"));
            packetResponse.GetPacketResponse(handshake, context);

            Assert.AreEqual(before, trainUpdateService.GetCurrentTickSequenceId());
        }
    }
}
