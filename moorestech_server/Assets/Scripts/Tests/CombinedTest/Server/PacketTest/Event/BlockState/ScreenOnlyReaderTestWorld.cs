using System;
using System.Collections.Generic;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using MessagePack;
using Mooresmaster.Model.BlocksModule;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using Tests.Module.TestMod;
using Tests.Util;
using Tests.Util.EnergySystem;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 画面だけが読む項目を出すブロック(回転生成機・回転発電機・駅・クリーンルームの機械)を並べた世界と、2人分の受け口
    // A world with the blocks whose items only their screens read (electric-to-gear, gear-to-electric, platform, clean-room machine) and sinks for two players
    public sealed class ScreenOnlyReaderTestWorld
    {
        public const int OpenPlayerId = 1;
        public const int OtherPlayerId = 2;
        public const int SettleTicks = 30;
        public static readonly Vector3Int RunningElectricToGearPos = new(0, 0, 0);
        public static readonly Vector3Int ElectricToGearPos = new(20, 0, 0);
        public static readonly Vector3Int GearToElectricPos = new(40, 0, 0);
        public static readonly Vector3Int PlatformPos = new(60, 0, 0);
        public static readonly Vector3Int CleanRoomMachinePos = new(80, 0, 0);

        public readonly CapturedEventSink Open;
        public readonly CapturedEventSink Other;
        public readonly SimpleGearGeneratorComponent GearDrive;
        public readonly float GearDriveRatedRpm;
        private readonly PacketResponseCreator _packetResponse;

        public ScreenOnlyReaderTestWorld()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _packetResponse = packetResponse;
            var world = ServerContext.WorldBlockDatastore;

            // 回転生成機は1台を満電力で回し続け、もう1台は電力なしで止めておく
            // One electric-to-gear generator runs on full power; the other sits unpowered
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, RunningElectricToGearPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var running);
            var modes = ((ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam).OutputModes;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, ElectricToGearPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);

            // 回転発電機は駆動源の回転を0と定格で切り替えて、停止と待機を行き来させる(始めは0)
            // The gear-to-electric generator moves between stopped and idle as its drive switches between 0 and rated rpm (0 at first)
            world.TryAddBlock(ForUnitTestModBlockId.TestGearToElectricGenerator, GearToElectricPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, GearToElectricPos + Vector3Int.right, BlockDirection.East, Array.Empty<BlockCreateParam>(), out var drive);
            var consumption = ((GearToElectricGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestGearToElectricGenerator).BlockParam).GearConsumption;
            GearDrive = drive.GetComponent<SimpleGearGeneratorComponent>();
            GearDriveRatedRpm = consumption.BaseRpm;
            GearDrive.SetGenerateRpm(0f);
            GearDrive.SetGenerateTorque(consumption.BaseTorque);

            world.TryAddBlock(ForUnitTestModBlockId.TestTrainItemPlatform, PlatformPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.CleanRoomMachineId, CleanRoomMachinePos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);

            // 電力は最後につなぐ(後から置いたブロックで電線網が組み直されると、テスト用に足した発電機が外れるため)
            // Power is wired last, since a rebuild of the wire network by later placements would drop the test generator
            ElectricWireTestUtil.WirePower(RunningElectricToGearPos, new Vector3Int(0, 0, 5), modes[running.GetComponent<ElectricToGearGeneratorComponent>().SelectedIndex].RequiredPower * 2f);

            // 落ち着くまで進めてから、それまでに届いた分を捨てる
            // Advance until things settle, then drop everything delivered so far
            Open = EventTestUtil.RegisterCaptureSink(serviceProvider, OpenPlayerId);
            Other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);
            AdvanceTicks(SettleTicks);
            Open.TakeAll();
            Other.TakeAll();
        }

        public void SetScreenOpen(int playerId, Vector3Int pos, bool isOpen)
        {
            var identifier = InventoryIdentifierMessagePack.CreateBlockMessage(pos);
            var payload = MessagePackSerializer.Serialize(new SubscribeInventoryProtocol.SubscribeInventoryRequestMessagePack(identifier, isOpen));
            _packetResponse.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
        }

        // その座標のブロックが状態の変化を通知した回数を数える(Value は読んだ時点までの回数)
        // Counts the state-change notifications of the block at the position (Value is the count so far)
        public static NotificationCount CountNotifications(Vector3Int pos)
        {
            var count = new NotificationCount();
            foreach (var observable in ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos).Block.GetComponents<IBlockStateObservable>()) observable.OnChangeBlockState.Subscribe(_ => count.Value++);
            return count;
        }

        public static byte[] CurrentValue(Vector3Int pos, string key)
        {
            return ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos).Block.GetBlockState().CurrentStateDetails[key];
        }

        // 受け口に溜まった分を取り出し、その座標にその項目が届いていたか
        // Takes what the sink holds and tells whether the item arrived for the position
        public static bool Received(CapturedEventSink sink, Vector3Int pos, string key)
        {
            return EventTestUtil.MergeBlockStates(StatesOf(sink), pos).ContainsKey(key);
        }

        public static List<BlockStateMessagePack> StatesOf(CapturedEventSink sink)
        {
            return EventTestUtil.ExtractBlockStates(sink.TakeAll());
        }

        public static void AdvanceTicks(int count)
        {
            for (var tick = 0; tick < count; tick++) GameUpdater.UpdateOneTick();
        }

        public sealed class NotificationCount
        {
            public int Value;
        }
    }
}
