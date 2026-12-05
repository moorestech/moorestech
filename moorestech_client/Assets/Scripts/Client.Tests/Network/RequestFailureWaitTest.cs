using System;
using System.Text.RegularExpressions;
using System.Threading;
using Client.Network.API;
using Client.Tests.PlaceSystem.TrainCostIntegration;
using Cysharp.Threading.Tasks;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using Server.Util.MessagePack;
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

        [TestCase(false)]
        [TestCase(true)]
        public void サブ在庫は失敗結果を維持して実際の通信理由を記録する(bool trainInventory)
        {
            using var capture = new PlacementPacketCapture();
            var identifier = trainInventory
                ? InventoryIdentifierMessagePack.CreateTrainMessage(1)
                : InventoryIdentifierMessagePack.CreateBlockMessage(Vector3Int.zero);
            var pending = capture.Api.Response.Inventory.GetInventory(identifier, CancellationToken.None);
            var sequenceId = ProtocolPacketHeader.Read(capture.ReadRequest()).SequenceId;

            // 本番の受信振り分けを通し、診断と既存の取得結果をそれぞれ確かめる
            // Exercise production dispatch and assert both the diagnostic and the existing query result
            LogAssert.Expect(LogType.Warning, "Inventory request failed: RequestFailed");
            capture.DispatchReceivedPacket(MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.Unknown, sequenceId)));
            Assert.AreEqual(UniTaskStatus.Succeeded, pending.Status);
            Assert.AreEqual(InventoryRequestResult.DeserializeFailed, pending.GetAwaiter().GetResult().Result);
        }

        [Test]
        public void 初期値は未受信で空の応答を受信済みにできない()
        {
            var result = default(PacketExchangeResult<RemoveBlockProtocol.RemoveBlockResponseMessagePack>);
            Assert.AreEqual(PacketWaitCompletionReason.NotReceived, result.Reason);
            Assert.IsNull(result.Response);
            Assert.IsFalse(result.TryGetServerFailure(out _));
            Assert.Throws<ArgumentNullException>(() => PacketExchangeResult<RemoveBlockProtocol.RemoveBlockResponseMessagePack>.Received(null));
        }
    }
}
