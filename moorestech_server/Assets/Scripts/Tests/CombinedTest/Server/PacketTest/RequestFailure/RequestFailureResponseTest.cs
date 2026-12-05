using System;
using System.Buffers;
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
            var context = BoundPacketContext.Bind(1);
            var request = MessagePackSerializer.Serialize(new GetChallengeInfoProtocol.RequestChallengeMessagePack { SequenceId = 42 });
            var normal = packet.GetPacketResponse(request, context);
            Assert.AreEqual(1, normal.Count);
            var challenge = MessagePackSerializer.Deserialize<GetChallengeInfoProtocol.ResponseChallengeInfoMessagePack>(normal[0]);
            Assert.AreEqual(GetChallengeInfoProtocol.ProtocolTag, challenge.Tag);
            Assert.AreEqual(42, challenge.SequenceId);

            // 本文を使わない登録済み処理でも、壊れた追加フィールドを拒否する
            // Reject an invalid extra field even when the registered handler ignores the body
            Array.Resize(ref request, request.Length + 1);
            request[0] = MessagePackCode.MinFixArray + 3;
            request[request.Length - 1] = MessagePackCode.NeverUsed;
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(request, context));
            Assert.AreEqual(42, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.Unknown, response.Kind);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void 要求の入れ子上限までは登録済み処理に渡す(int levelsBeyondLimit)
        {
            const int sequenceId = 43;
            var packet = CreatePacket();
            var additionalDepth = MessagePackSecurity.UntrustedData.MaximumObjectGraphDepth - 1 + levelsBeyondLimit;
            var request = CreateRemoveRequestWithNestedExtraField(sequenceId, additionalDepth);
            var context = BoundPacketContext.Bind(1);

            // 上限の直後に限り、撤去用フォーマッターより先に本文検証で拒否する
            // Only the request just beyond the limit is rejected before the removal formatter runs
            if (levelsBeyondLimit > 0)
            {
                LogAssert.Expect(LogType.Error, new Regex("Request nesting exceeds the MessagePack depth limit"));
                var failure = ReadSingleFailure(packet.GetPacketResponse(request, context));
                Assert.AreEqual(sequenceId, failure.SequenceId);
                Assert.AreEqual(RequestFailureKind.Unknown, failure.Kind);
                return;
            }

            var responses = packet.GetPacketResponse(request, context);
            Assert.AreEqual(1, responses.Count);
            var response = MessagePackSerializer.Deserialize<RemoveBlockProtocol.RemoveBlockResponseMessagePack>(responses[0]);
            Assert.AreEqual(RemoveBlockProtocol.ProtocolTag, response.Tag);
            Assert.AreEqual(sequenceId, response.SequenceId);
            Assert.IsFalse(response.Success);
        }

        private static byte[] CreateRemoveRequestWithNestedExtraField(int sequenceId, int additionalDepth)
        {
            // 空の座標を指定し、実ハンドラーを通してもワールドの状態を変更しない
            // Address an empty position so the real handler leaves the world state untouched
            var request = MessagePackSerializer.Serialize(new RemoveBlockProtocol.RemoveBlockProtocolMessagePack(new Vector3Int(1000000, 0, 1000000)) { SequenceId = sequenceId });
            var reader = new MessagePackReader(request);
            var fieldCount = reader.ReadArrayHeader();
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new MessagePackWriter(buffer);
            writer.WriteArrayHeader(fieldCount + 1);
            writer.WriteRaw(request.AsSpan((int)reader.Consumed));

            // 配列とマップを入れ子にして両方の深さを検査する
            // Nest both arrays and maps to exercise depth counting for both
            for (var level = 0; level < additionalDepth; level++)
            {
                if (level % 2 == 0)
                {
                    writer.WriteArrayHeader(1);
                }
                else
                {
                    writer.WriteMapHeader(1);
                    writer.Write(0);
                }
            }
            writer.WriteNil();
            writer.Flush();
            return buffer.WrittenSpan.ToArray();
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
            var response = MessagePackSerializer.Deserialize<RequestFailureResponseMessagePack>(responses[0]);
            Assert.AreEqual("va:requestFailure", response.Tag);
            return response;
        }
    }
}
