using System;
using System.Collections.Generic;
using System.Linq;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using Tests.Module.TestMod;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 通知ごとの画面用全項目が、画面を開いているプレイヤーにだけ届くことを確かめる（ADR 0109）
    // Verifies every notice sends all screen items only to players with that screen open (ADR 0109)
    public class OpenScreenBlockStateDeliveryTest
    {
        private const int OpenPlayerId = 1;
        private const int OtherPlayerId = 2;
        // Pos はシャフト(自分では状態を出さないので、テストが作った項目だけで検証できる)、MachinePos は本物の機械
        // Pos holds a shaft (it reports no state, so hand-made items are checked in isolation); MachinePos holds a real machine
        private static readonly Vector3Int Pos = new(3, 0, 3);
        private static readonly Vector3Int MachinePos = new(8, 0, 3);
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;
        private const string CommonKey = CommonMachineBlockStateDetail.BlockStateDetailKey;

        private PacketResponseCreator _packetResponse;
        private ChangeBlockStateEventPacket _packet;
        private CapturedEventSink _open;
        private CapturedEventSink _other;
        private WorldBlockData _blockData;

        [SetUp]
        public void SetUp()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _packetResponse = packetResponse;
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, Pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.MachineId, MachinePos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            _open = EventTestUtil.RegisterCaptureSink(serviceProvider, OpenPlayerId);
            _other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);
            GameUpdater.UpdateOneTick();
            _open.TakeAll();
            _other.TakeAll();
            _packet = serviceProvider.GetService<ChangeBlockStateEventPacket>();
            _blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(Pos);
        }

        private void SetScreenOpen(int playerId, Vector3Int pos, bool isOpen)
        {
            var identifier = InventoryIdentifierMessagePack.CreateBlockMessage(pos);
            var payload = MessagePackSerializer.Serialize(new SubscribeInventoryProtocol.SubscribeInventoryRequestMessagePack(identifier, isOpen));
            _packetResponse.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
        }

        // 全員向けはWire、画面用はMachineと固定値のCommonを使う
        // Use Wire for broadcast, and Machine and a fixed Common value for the screen
        private static BlockState State(byte wire, byte machine)
        {
            var items = new Dictionary<string, byte[]> { ["Wire"] = new[] { wire }, [MachineKey] = new[] { machine }, [CommonKey] = new byte[] { 9 } };
            return new BlockState(items, new HashSet<string> { MachineKey, CommonKey });
        }

        private static List<BlockStateMessagePack> StatesOf(CapturedEventSink sink)
        {
            return EventTestUtil.ExtractBlockStates(sink.TakeAll());
        }

        [Test]
        public void 誰も開いていないブロックの画面用の項目は誰にも届かない()
        {
            _packet.QueueChangedState((State(1, 1), _blockData));
            EventTestUtil.CommitBlockStates();

            var states = StatesOf(_other);
            Assert.AreEqual(1, states.Count);
            CollectionAssert.AreEquivalent(new[] { "Wire" }, states[0].CurrentStateDetail.Keys);

            // 画面用の項目だけが変わったtickは、全員向けの束を送らない
            // A tick where only the open-screen item changed sends no broadcast bundle
            _packet.QueueChangedState((State(1, 2), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_other).Count);
        }

        [Test]
        public void 開いた時点で画面用の項目の現在値がその人にだけ1回届く()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            EventTestUtil.CommitBlockStates();

            // 本物の機械の状態から、出し手が画面用と宣言した項目(機械の進捗と共通の状態)だけが届く
            // From the real machine state, only the items their reporters declared open-screen-only (machine progress and the common state) arrive
            var states = StatesOf(_open);
            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(BlockStateMessageKind.OpenScreen, states[0].Kind);
            Assert.IsTrue(states[0].CurrentStateDetail.ContainsKey(MachineKey));
            Assert.IsTrue(states[0].CurrentStateDetail.ContainsKey(CommonKey));
            var openScreenOnlyKeys = ServerContext.WorldBlockDatastore.GetOriginPosBlock(MachinePos).Block.GetBlockState().OpenScreenOnlyKeys;
            Assert.IsTrue(states[0].CurrentStateDetail.Keys.All(openScreenOnlyKeys.Contains));
            Assert.AreEqual(0, StatesOf(_other).Count, "other players get nothing");

            // 次のtickに通知が無ければ、画面を開いたときの現在値は再送しない
            // With no notice on the next tick, do not resend the opening snapshot
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);
        }

        [Test]
        public void 開いている間は同じ画面用の値も通知のたびに届き閉じると届かない()
        {
            // シャフトは画面用の項目を持たないので、開いた時点では何も届かない
            // A shaft has no open-screen item, so nothing arrives at open time
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);

            var sameState = State(1, 5);
            _packet.QueueChangedState((sameState, _blockData));
            EventTestUtil.CommitBlockStates();
            var opened = StatesOf(_open);
            CollectionAssert.AreEqual(new byte[] { 5 }, EventTestUtil.MergeBlockStates(opened, Pos)[MachineKey]);
            Assert.IsTrue(opened.Any(state => state.Kind == BlockStateMessageKind.OpenScreen), "sent as an open-screen state");
            Assert.IsFalse(StatesOf(_other).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "the open-screen item never reaches other players");

            // 同じ値の通知でも、購読者にだけ画面用の状態が届く
            // An identical notice still sends screen state to the subscriber alone
            _packet.QueueChangedState((sameState, _blockData));
            EventTestUtil.CommitBlockStates();
            var repeated = StatesOf(_open).Single();
            Assert.AreEqual(BlockStateMessageKind.OpenScreen, repeated.Kind);
            CollectionAssert.AreEqual(new byte[] { 5 }, repeated.CurrentStateDetail[MachineKey]);
            Assert.IsEmpty(StatesOf(_other));

            SetScreenOpen(OpenPlayerId, Pos, false);
            _packet.QueueChangedState((State(1, 6), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.IsFalse(StatesOf(_open).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "nothing after the screen closed");
        }

        [Test]
        public void 画面用の二項目のうち一項目だけが変わっても両方届く()
        {
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            _packet.QueueChangedState((State(1, 5), _blockData));
            EventTestUtil.CommitBlockStates();
            var first = StatesOf(_open).Single(state => state.Kind == BlockStateMessageKind.OpenScreen);
            CollectionAssert.AreEquivalent(new[] { MachineKey, CommonKey }, first.CurrentStateDetail.Keys);
            var broadcast = StatesOf(_other).Single();
            Assert.AreEqual(BlockStateMessageKind.Changed, broadcast.Kind);
            CollectionAssert.AreEquivalent(new[] { "Wire" }, broadcast.CurrentStateDetail.Keys);

            // Machineだけ変えてもCommonを送り直し、変わらないWireは送らない
            // Changing only Machine resends Common too, but not the unchanged Wire
            _packet.QueueChangedState((State(1, 6), _blockData));
            EventTestUtil.CommitBlockStates();
            var next = StatesOf(_open).Single();
            Assert.AreEqual(BlockStateMessageKind.OpenScreen, next.Kind);
            CollectionAssert.AreEquivalent(new[] { MachineKey, CommonKey }, next.CurrentStateDetail.Keys);
            CollectionAssert.AreEqual(new byte[] { 6 }, next.CurrentStateDetail[MachineKey]);
            CollectionAssert.AreEqual(new byte[] { 9 }, next.CurrentStateDetail[CommonKey]);
            Assert.IsEmpty(StatesOf(_other));
        }

        [Test]
        public void 変わった後tick末尾までに閉じた人には送らない()
        {
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            _open.TakeAll();

            // 変わった時点では開いているが、束を送る前に閉じる
            // Open at change time, but closed before the bundle goes out
            _packet.QueueChangedState((State(1, 5), _blockData));
            SetScreenOpen(OpenPlayerId, Pos, false);
            EventTestUtil.CommitBlockStates();

            Assert.IsFalse(StatesOf(_open).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)));
        }

        [Test]
        public void 開いた合図の直後に閉じた人には開いた時点の現在値を送らない()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            SetScreenOpen(OpenPlayerId, MachinePos, false);
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, StatesOf(_open).Count);
        }
    }
}
