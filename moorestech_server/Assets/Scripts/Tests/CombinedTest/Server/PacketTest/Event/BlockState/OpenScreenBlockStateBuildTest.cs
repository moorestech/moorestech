using System;
using System.Collections.Generic;
using System.Linq;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.World.Interface.DataStore;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using Tests.CombinedTest.Core.Miner;
using Tests.Module.TestMod;
using Tests.Util.PlayerIdentity;
using UniRx;
using UnityEngine;
using static Tests.CombinedTest.Server.PacketTest.Event.OpenScreenStateBuildTestTemplate;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    public class OpenScreenBlockStateBuildTest
    {
        private const int Viewer = 1;
        private static readonly Vector3Int Pos = new(3, 0, 3);
        private PacketResponseCreator _packets;
        private CapturedEventSink _viewer;
        private CapturedEventSink _other;

        [SetUp]
        public void SetUp()
        {
            var (packets, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _packets = packets;
            _viewer = EventTestUtil.RegisterCaptureSink(services, Viewer);
            _other = EventTestUtil.RegisterCaptureSink(services, 2);
        }

        [Test]
        public void 購読者ゼロの電気採掘機は採掘中も状態を生成しない()
        {
            var (miner, processor) = MinerStateDetailTestUtil.PlacePoweredMiner();
            var counter = EventTestUtil.InstallBuildCounter(miner);
            Take(_viewer);

            // 給電・採掘の通知が続く状態で、詳細生成だけが省かれることを確かめる
            // Verify state builds are skipped while a powered, mining processor keeps notifying
            var notifications = 0;
            using var subscription = processor.OnChangeBlockState.Subscribe(_ => notifications++);
            GameUpdater.RunFrames(3);
            Assert.GreaterOrEqual(notifications, 3);
            Assert.Zero(counter.Count);
            Assert.IsEmpty(Take(_viewer));
            miner.GetBlockState();
            Assert.AreEqual(1, counter.Count, "The probe must see an explicit state read.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 閉じている間の値を開き直しで受け取った後に元の値が差分で届く(bool mixed)
        {
            var screen = Place(mixed).GetComponent<ScreenDetail>();
            SetScreen(true);
            EventTestUtil.CommitBlockStates();
            Take(_viewer);
            screen.Publish(1);
            EventTestUtil.CommitBlockStates();
            var firstChange = Take(_viewer).Single(state => state.Kind == BlockStateMessageKind.OpenScreen);
            CollectionAssert.AreEqual(new byte[] { 1 }, firstChange.CurrentStateDetail[ScreenKey]);
            Take(_other);

            SetScreen(false);
            var before = screen.Builds;
            screen.Publish(2);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(before, screen.Builds);
            Assert.IsEmpty(Take(_viewer));

            SetScreen(true);
            EventTestUtil.CommitBlockStates();
            CollectionAssert.AreEqual(new byte[] { 2 }, Take(_viewer).Single().CurrentStateDetail[ScreenKey]);
            screen.Publish(1);
            EventTestUtil.CommitBlockStates();
            CollectionAssert.AreEqual(new byte[] { 1 }, Take(_viewer).Single().CurrentStateDetail[ScreenKey]);
            Assert.IsEmpty(Take(_other));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 初期プルは画面用の項目を送らずその差分基準も更新しない(bool mixed)
        {
            var screen = Place(mixed).GetComponent<ScreenDetail>();
            SetScreen(true);
            EventTestUtil.CommitBlockStates();
            Take(_viewer);
            screen.Publish(1);
            EventTestUtil.CommitBlockStates();
            Take(_viewer);
            Take(_other);

            // 明示取得のFullに画面用の値は入らないので、後続の通知で初めて届く
            // The Full reply does not carry the screen value; the next notice must still deliver it
            screen.SetValue(2);
            var request = new RequestBlockStateProtocol.RequestBlockStateProtocolMessagePack(Pos);
            _packets.GetPacketResponse(MessagePackSerializer.Serialize(request), BoundPacketContext.Bind(2));
            screen.Publish(2);
            EventTestUtil.CommitBlockStates();

            var full = Take(_other).Single();
            Assert.AreEqual(BlockStateMessageKind.Full, full.Kind);
            CollectionAssert.AreEquivalent(mixed ? new[] { EveryoneKey } : Array.Empty<string>(), full.CurrentStateDetail.Keys);
            CollectionAssert.AreEqual(new byte[] { 2 }, Take(_viewer).Single(s => s.Kind == BlockStateMessageKind.OpenScreen).CurrentStateDetail[ScreenKey]);
        }

        [Test]
        public void 同じtickで開閉しても通知時の途中状態と最新値を区別する()
        {
            var screen = Place(false).GetComponent<ScreenDetail>();
            SetScreen(true);
            screen.Publish(1);
            SetScreen(false);
            screen.Publish(2);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(1, screen.Builds, "The closed change and canceled current-value request must not build.");
            Assert.IsEmpty(Take(_viewer));

            SetScreen(true);
            screen.Publish(3);
            screen.Publish(4);
            screen.SetValue(5);
            EventTestUtil.CommitBlockStates();
            CollectionAssert.AreEqual(new byte[] { 3, 4, 5 }, Take(_viewer).Select(state => state.CurrentStateDetail[ScreenKey][0]));
            Assert.AreEqual(4, screen.Builds);
            Assert.IsEmpty(Take(_other));
        }

        [Test]
        public void 全員向けの項目が混在しても発火元で生成の要否を決める()
        {
            var block = Place(true);
            var screen = block.GetComponent<ScreenDetail>();
            var everyone = block.GetComponents<TestDetail>().Single(detail => detail != screen);
            screen.Publish(2);
            EventTestUtil.CommitBlockStates();
            Assert.Zero(screen.Builds);
            Assert.Zero(everyone.Builds);
            Assert.IsEmpty(Take(_viewer));
            Assert.IsEmpty(Take(_other));

            everyone.Publish(1);
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(1, screen.Builds);
            Assert.AreEqual(1, everyone.Builds);
            var broadcast = Take(_other).Single();
            Assert.AreEqual(BlockStateMessageKind.Changed, broadcast.Kind);
            CollectionAssert.AreEquivalent(new[] { EveryoneKey }, broadcast.CurrentStateDetail.Keys);
            CollectionAssert.AreEqual(new byte[] { 1 }, broadcast.CurrentStateDetail[EveryoneKey]);
            CollectionAssert.AreEqual(new byte[] { 1 }, Take(_viewer).Single().CurrentStateDetail[EveryoneKey]);
        }

        [Test]
        public void 撤去前の差分と開いた時の送信は同じ座標の新しいブロックに残らない()
        {
            var old = Place(false).GetComponent<ScreenDetail>();
            SetScreen(true);
            old.Publish(1);
            Assert.IsTrue(ServerContext.WorldBlockDatastore.RemoveBlock(Pos, BlockRemoveReason.ManualRemove));
            var replacement = Place(false).GetComponent<ScreenDetail>();
            EventTestUtil.CommitBlockStates();
            Assert.IsEmpty(Take(_viewer));
            Assert.Zero(replacement.Builds);

            SetScreen(true);
            replacement.Publish(1);
            replacement.SetValue(2);
            EventTestUtil.CommitBlockStates();
            CollectionAssert.AreEqual(new byte[] { 1, 2 }, Take(_viewer).Select(state => state.CurrentStateDetail[ScreenKey][0]));
        }

        private IBlock Place(bool mixed)
        {
            var id = ForUnitTestModBlockId.Shaft;
            Install(id, mixed);
            Assert.IsTrue(ServerContext.WorldBlockDatastore.TryAddBlock(id, Pos, BlockDirection.North, out var block));
            return block;
        }

        private void SetScreen(bool open)
        {
            var request = new SubscribeInventoryProtocol.SubscribeInventoryRequestMessagePack(InventoryIdentifierMessagePack.CreateBlockMessage(Pos), open);
            _packets.GetPacketResponse(MessagePackSerializer.Serialize(request), BoundPacketContext.Bind(Viewer));
        }

        private static List<BlockStateMessagePack> Take(CapturedEventSink sink) => EventTestUtil.ExtractBlockStates(sink.TakeAll());
    }
}
