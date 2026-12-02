using System;
using System.Text.RegularExpressions;
using Client.Network.API;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.Network
{
    public class RequestFailureWaitTest
    {
        [SetUp]
        public void SetUp()
        {
            // MessagePackの解決に要るサーバー依存を先に構築する
            // Build server dependencies MessagePack resolution relies on
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 失敗応答の復号は応答なし_RequestFailed_種類を返す()
        {
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.ItemStackCountExceedsMaxStack, 3));
            var result = PacketWaitResultDecoder.Decode<RemoveBlockProtocol.RemoveBlockResponseMessagePack>("va:removeBlock", data, PacketWaitCompletionReason.RequestFailed);
            Assert.IsNull(result.Response);
            Assert.AreEqual(PacketWaitCompletionReason.RequestFailed, result.Reason);
            Assert.IsTrue(result.TryGetServerFailure(out var kind));
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, kind);
        }

        [Test]
        public void 本体が欠けても見出しの失敗は原因不明として返す()
        {
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.ItemStackCountExceedsMaxStack, 3));
            // TagとSequenceIdを残し、末尾1バイトの失敗種別を落とす
            // Keep Tag and SequenceId but truncate the final one-byte failure kind
            Array.Resize(ref data, data.Length - 1);
            var header = ProtocolPacketHeader.Read(data);
            Assert.IsTrue(header.IsRequestFailure);
            Assert.AreEqual(3, header.SequenceId);

            LogAssert.Expect(LogType.Error, new Regex("デシリアライズに失敗しました。Tag:va:removeBlock"));
            var result = PacketWaitResultDecoder.Decode<RemoveBlockProtocol.RemoveBlockResponseMessagePack>("va:removeBlock", data, PacketWaitCompletionReason.RequestFailed);
            Assert.IsNull(result.Response);
            Assert.AreEqual(PacketWaitCompletionReason.RequestFailed, result.Reason);
            Assert.IsTrue(result.TryGetServerFailure(out var kind));
            Assert.AreEqual(RequestFailureKind.Unknown, kind);
        }

        [Test]
        public void 受信済みの復号は応答を返す()
        {
            var data = MessagePackSerializer.Serialize(new RemoveBlockProtocol.RemoveBlockResponseMessagePack(true, RemoveBlockProtocol.RemoveBlockFailureReason.InventoryFull));
            var result = PacketWaitResultDecoder.Decode<RemoveBlockProtocol.RemoveBlockResponseMessagePack>("va:removeBlock", data, PacketWaitCompletionReason.Received);
            Assert.IsTrue(result.Response.Success);
            Assert.AreEqual(PacketWaitCompletionReason.Received, result.Reason);
            Assert.IsFalse(result.TryGetServerFailure(out _));
        }
    }
}
