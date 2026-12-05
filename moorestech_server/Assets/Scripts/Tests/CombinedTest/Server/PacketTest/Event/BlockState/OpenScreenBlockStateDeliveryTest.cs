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
    // 機械の進捗などの画面用のブロック状態が、その画面を開いているプレイヤーにだけ届くことを確かめる(ADR 0109)
    // Verifies open-screen block states such as machine progress reach only the players who have that screen open (ADR 0109)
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

        // 全員向けの項目1つ(Wire)と、出し手が画面用と宣言した項目1つ(MachineBlock)を持つ状態
        // A state with one broadcast item (Wire) and one item its reporter declared open-screen-only (MachineBlock)
        private static BlockState State(byte wire, byte machine)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new[] { wire }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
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

            // 次のtickに変化が無ければ何も届かない
            // Nothing arrives on the next tick without a change
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);
        }

        [Test]
        public void 開いている間は変わった画面用の項目がその人にだけ届き閉じると届かない()
        {
            // シャフトは画面用の項目を持たないので、開いた時点では何も届かない
            // A shaft has no open-screen item, so nothing arrives at open time
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);

            _packet.QueueChangedState((State(1, 5), _blockData));
            EventTestUtil.CommitBlockStates();
            var opened = StatesOf(_open);
            CollectionAssert.AreEqual(new byte[] { 5 }, EventTestUtil.MergeBlockStates(opened, Pos)[MachineKey]);
            Assert.IsTrue(opened.Any(state => state.Kind == BlockStateMessageKind.OpenScreen), "sent as an open-screen state");
            Assert.IsFalse(StatesOf(_other).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "the open-screen item never reaches other players");

            SetScreenOpen(OpenPlayerId, Pos, false);
            _packet.QueueChangedState((State(1, 6), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.IsFalse(StatesOf(_open).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "nothing after the screen closed");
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
