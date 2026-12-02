using System;
using System.Threading;
using Client.Network.API;
using Client.Tests.PlaceSystem.TrainCostIntegration;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using Game.Train.Unit;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Tests.Module.TestMod;
using UnityEngine;

namespace Client.Tests.UIState.DragDelete.Completion
{
    public class LateRemovalResponseTest
    {
        [SetUp]
        public void SetUp()
        {
            // 通信APIが参照するサーバー依存を先に構築する
            // Initialize server dependencies before constructing the network API
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [TestCase(0, true)] [TestCase(0, false)]
        [TestCase(1, true)] [TestCase(1, false)]
        [TestCase(2, true)] [TestCase(2, false)]
        [TestCase(3, true)] [TestCase(3, false)]
        public void IndividualRequestRetainsItsResponseAfterUiDeadline(int kind, bool success)
        {
            using var capture = new PlacementPacketCapture();
            var result = Send(capture.Api, kind);
            var sequence = ProtocolPacketHeader.Read(capture.ReadRequest()).SequenceId;
            var waiter = capture.Waiters[sequence];
            // 同じsequenceの待機は10秒でも一日後でも期限切れにしない
            // The same sequence remains pending past ten seconds and even one day
            Assert.IsFalse(waiter.HasExpired(waiter.SendTime + PacketExchangeManager.ResponseTimeout));
            Assert.IsFalse(waiter.HasExpired(waiter.SendTime.AddDays(1)));
            Assert.AreEqual(UniTaskStatus.Pending, result.Status);
            Respond(capture, sequence, kind, success);
            Assert.AreEqual(success, result.GetAwaiter().GetResult());
        }

        [Test]
        public void MixedResponsesCanArriveInReverseOrderWithoutCrossCompleting()
        {
            using var capture = new PlacementPacketCapture();
            var first = Send(capture.Api, 0);
            var firstSequence = ProtocolPacketHeader.Read(capture.ReadRequest()).SequenceId;
            var second = Send(capture.Api, 3);
            var secondSequence = ProtocolPacketHeader.Read(capture.ReadRequest()).SequenceId;
            Respond(capture, secondSequence, 3, false);
            Assert.IsFalse(second.GetAwaiter().GetResult());
            Assert.AreEqual(UniTaskStatus.Pending, first.Status);
            Respond(capture, firstSequence, 0, true);
            Assert.IsTrue(first.GetAwaiter().GetResult());
        }

        [Test]
        public void TrainRemovalUsesTheSharedDeadline()
        {
            using var capture = new PlacementPacketCapture();
            var pending = capture.Api.Response.Removal.RemoveTrain(new TrainCarInstanceId(1), CancellationToken.None);
            var sequence = ProtocolPacketHeader.Read(capture.ReadRequest()).SequenceId;
            var waiter = capture.Waiters[sequence];
            var deadline = waiter.SendTime + PacketExchangeManager.ResponseTimeout;
            Assert.IsFalse(waiter.HasExpired(deadline.AddTicks(-1)));
            Assert.IsTrue(waiter.HasExpired(deadline));

            // 同じ要求を通常配送で完了させる
            // Complete that request through normal dispatch
            var response = new RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack(true, RemoveTrainCarProtocol.RemoveTrainCarFailureReason.None) { SequenceId = sequence };
            capture.DispatchReceivedPacket(MessagePackSerializer.Serialize(response));
            Assert.AreEqual(PacketWaitCompletionReason.Received, pending.GetAwaiter().GetResult().Reason);
        }

        private static async UniTask<bool> Send(VanillaApi api, int kind)
        {
            // 4つのproduction要求口を直接通し、テスト専用応答口を作らない
            // Exercise all four production request APIs without a test-only response API
            switch (kind)
            {
                case 0: return (await api.Response.Block.BlockRemoveIfInstanceAwaitFinal(Vector3Int.zero, new BlockInstanceId(1), CancellationToken.None)).Response.Success;
                case 1: return (await api.Response.Removal.DisconnectRail(0, Guid.NewGuid(), 1, Guid.NewGuid(), CancellationToken.None)).Response.Success;
                case 2: return (await api.Response.Removal.DisconnectElectricWire(Vector3Int.zero, Vector3Int.one, CancellationToken.None)).Response.IsSuccess;
                case 3: return (await api.Response.Removal.DisconnectGearChain(Vector3Int.zero, Vector3Int.one, CancellationToken.None)).Response.IsSuccess;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static void Respond(PlacementPacketCapture capture, int sequence, int kind, bool success)
        {
            // 送信時のIDで通常応答を配送する
            // Route normal responses with the sequence ID from the wire
            byte[] data = kind switch
            {
                0 => Serialize(new RemoveBlockProtocol.RemoveBlockResponseMessagePack(success, RemoveBlockProtocol.RemoveBlockFailureReason.InventoryFull)),
                1 => Serialize(RailConnectionEditProtocol.ResponseRailConnectionEditMessagePack.Create(success, RailConnectionEditProtocol.RailConnectionEditFailureReason.NotEnoughInventorySpace, RailConnectionEditProtocol.RailEditMode.Disconnect)),
                2 => Serialize(new ElectricWireDisconnectProtocol.ElectricWireDisconnectResponse(success, Server.Protocol.PacketResponse.Util.ElectricWire.Placement.ElectricWirePlacementFailureReason.InventoryFull)),
                3 => Serialize(new GearChainConnectionEditProtocol.GearChainConnectionEditResponse(success, "InventoryFull")),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
            capture.DispatchReceivedPacket(data);

            #region Internal

            byte[] Serialize<T>(T response) where T : ProtocolMessagePackBase
            {
                response.SequenceId = sequence;
                return MessagePackSerializer.Serialize(response);
            }

            #endregion
        }
    }
}
