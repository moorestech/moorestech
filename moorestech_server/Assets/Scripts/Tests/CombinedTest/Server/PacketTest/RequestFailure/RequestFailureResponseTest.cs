using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core.Item.Interface;
using Game.Context;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using Tests.Module.TestMod;
using Tests.Util.PlayerIdentity;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Server.PacketTest.RequestFailure
{
    public class RequestFailureResponseTest
    {
        [Test]
        public void 未登録の要求は種類Unknownの失敗応答を同じSequenceIdで返す()
        {
            var packet = CreatePacket();
            var request = MessagePackSerializer.Serialize(new ProtocolMessagePackBase { Tag = "va:notRegistered", SequenceId = 7 });
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(request, BoundPacketContext.Bind(1)));

            Assert.AreEqual(RequestFailureResponseMessagePack.ProtocolTag, response.Tag);
            Assert.AreEqual(7, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.Unknown, response.Kind);
        }

        [Test]
        public void 上限超えのアイテム生成は種類ItemStackCountExceedsMaxStackの失敗応答を返す()
        {
            var packet = CreatePacket();
            var itemId = ForUnitTestItemId.ItemId4;
            var command = new SendCommandProtocol.SendCommandProtocolMessagePack($"give {itemId.AsPrimitive()} 230") { SequenceId = 9 };
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(MessagePackSerializer.Serialize(command), BoundPacketContext.Bind(1)));

            Assert.AreEqual(9, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, response.Kind);
        }

        [Test]
        public void 読めない要求は何も返さない()
        {
            var packet = CreatePacket();
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));
            Assert.AreEqual(0, packet.GetPacketResponse(new byte[] { 0xc1 }, BoundPacketContext.Bind(1)).Count);
        }

        [Test]
        public void SequenceIdのない要求は何も返さない()
        {
            var packet = CreatePacket();
            var request = MessagePackSerializer.Serialize(new[] { "va:notRegistered" });
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            Assert.IsEmpty(packet.GetPacketResponse(request, BoundPacketContext.Bind(1)));
        }

        [Test]
        public void 本体だけ読めない要求は同じSequenceIdで失敗応答を返す()
        {
            var packet = CreatePacket();
            // 配列のTagとSequenceIdは正常で、3番目のフィールドだけが無効
            // The array has a valid Tag and SequenceId, but an invalid third field
            var request = new byte[] { 0x93, 0xa1, (byte)'x', 42, 0xc1 };
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(request, BoundPacketContext.Bind(1)));
            Assert.AreEqual(42, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.Unknown, response.Kind);
        }

        [Test]
        public void 上限超えのItemStack生成は専用の例外型を投げる()
        {
            CreatePacket();
            var itemId = ForUnitTestItemId.ItemId4;
            Assert.Throws<ItemStackCountExceedsMaxStackException>(() => ServerContext.ItemStackFactory.Create(itemId, 101));
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, RequestFailureClassifier.Classify(new ItemStackCountExceedsMaxStackException("x")));
            Assert.AreEqual(RequestFailureKind.Unknown, RequestFailureClassifier.Classify(new InvalidOperationException()));
        }

        private static PacketResponseCreator CreatePacket()
        {
            var (packet, _) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            return packet;
        }

        private static RequestFailureResponseMessagePack ReadSingleFailure(List<byte[]> responses)
        {
            Assert.AreEqual(1, responses.Count);
            return MessagePackSerializer.Deserialize<RequestFailureResponseMessagePack>(responses[0]);
        }
    }
}
