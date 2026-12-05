using System;
using System.Collections.Generic;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.PlayerConnection;
using Game.PlayerInventory.Interface.Subscription;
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
    // 画面用のブロック状態の配信の、接続・ブロックの寿命にまたがる場面(切断・初回取得・撤去)と、配り先の集合の持ち方を確かめる(ADR 0109)
    // Verifies open-screen block-state delivery across connection and block lifetimes (disconnect, initial pull, removal) and how the delivery set is held (ADR 0109)
    public class OpenScreenBlockStateLifecycleTest
    {
        private const int OpenPlayerId = 1;
        private const int OtherPlayerId = 2;
        private static readonly Vector3Int Pos = new(3, 0, 3);
        private static readonly Vector3Int MachinePos = new(8, 0, 3);
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;

        private ServiceProvider _serviceProvider;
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
            _serviceProvider = serviceProvider;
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

        private static BlockState State(byte wire, byte machine)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new[] { wire }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
        }

        private static List<BlockStateMessagePack> StatesOf(CapturedEventSink sink)
        {
            return EventTestUtil.ExtractBlockStates(sink.TakeAll());
        }

        [Test]
        public void 同じブロックの状態は毎回同じ配り先の集合を持つ()
        {
            // BlockSystem は配り先の集合を1個だけ持つ。GetBlockState のたびに作ると、稼働中の機械の数だけ毎tick確保する
            // BlockSystem keeps a single delivery set; building one per GetBlockState would allocate every tick per running machine
            var block = ServerContext.WorldBlockDatastore.GetOriginPosBlock(MachinePos).Block;
            var first = block.GetBlockState();
            var second = block.GetBlockState();

            Assert.AreSame(first.OpenScreenOnlyKeys, second.OpenScreenOnlyKeys);
            Assert.IsTrue(first.OpenScreenOnlyKeys.Contains(MachineKey));
            Assert.AreEqual(first.OpenScreenOnlyKeys.Count, second.OpenScreenOnlyKeys.Count);
        }

        [Test]
        public void 画面を開いたまま切断したプレイヤーの購読は消える()
        {
            var subscriptions = _serviceProvider.GetService<IInventorySubscriptionStore>();
            var connections = _serviceProvider.GetService<PlayerConnectionRegistry>();
            connections.Register(OpenPlayerId);
            SetScreenOpen(OpenPlayerId, Pos, true);
            Assert.IsTrue(subscriptions.HasBlockSubscribers(Pos));

            // 切断の確定(本番は tick 末尾の ConnectionDisconnectEntry → PlayerConnectionBinding.Unregister)
            // The disconnect being finalized (in production: ConnectionDisconnectEntry at the tick end → PlayerConnectionBinding.Unregister)
            connections.Unregister(OpenPlayerId);

            Assert.IsFalse(subscriptions.HasBlockSubscribers(Pos), "no subscriber is left after the disconnect");
            Assert.AreEqual(0, subscriptions.GetSubscribers(new BlockInventorySubInventoryIdentifier(Pos)).Count);
        }

        [Test]
        public void 初回取得には画面用の項目を載せず全項目の種類で送る()
        {
            _packet.QueueStateForInitialPull((State(1, 1), _blockData));
            EventTestUtil.CommitBlockStates();

            var states = StatesOf(_other);
            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, states[0].Kind);
            CollectionAssert.AreEquivalent(new[] { "Wire" }, states[0].CurrentStateDetail.Keys);

            // 初期取得で送ったWireは同じ値のままなら差分に載らない
            // Wire was sent in the initial pull, so its unchanged value must not be broadcast again
            _packet.QueueChangedState((State(1, 2), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.IsEmpty(StatesOf(_other));

            // 全員向けの項目が無いブロックでも、空の全項目が届く
            // Even a block without broadcast items gets an empty full state
            _packet.QueueStateForInitialPull((new BlockState(new Dictionary<string, byte[]> { [MachineKey] = new byte[] { 1 } }, new HashSet<string> { MachineKey }), _blockData));
            EventTestUtil.CommitBlockStates();
            var machineOnly = StatesOf(_other);
            Assert.AreEqual(1, machineOnly.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, machineOnly[0].Kind);
            Assert.AreEqual(0, machineOnly[0].CurrentStateDetail.Count);
        }

        [Test]
        public void 撤去したブロックへの開いた時点の送信は捨てられる()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            ServerContext.WorldBlockDatastore.RemoveBlock(MachinePos, BlockRemoveReason.ManualRemove);
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, StatesOf(_open).Count);
        }
    }
}
