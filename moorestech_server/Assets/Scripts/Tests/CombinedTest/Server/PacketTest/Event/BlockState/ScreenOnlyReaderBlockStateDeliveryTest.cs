using System.Linq;
using Game.Block.Blocks.CleanRoom.Machine;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.GearToElectric;
using Game.Block.Blocks.TrainRail;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using NUnit.Framework;
using Server.Event.EventReceive;
using Tests.Util;
using UnityEngine;
using static Tests.CombinedTest.Server.PacketTest.Event.ScreenOnlyReaderTestWorld;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 読み手がそのブロックの画面だけの項目(回転生成機・回転発電機・駅の積み下ろし・クリーンルームの稼働可否)が、画面を開いている人にだけ届くことを確かめる(ADR 0109)
    // Verifies items read only by the block's screen (electric-to-gear, gear-to-electric, platform transfer, clean-room operability) reach only players with that screen open (ADR 0109)
    public class ScreenOnlyReaderBlockStateDeliveryTest
    {
        private ScreenOnlyReaderTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            _world = new ScreenOnlyReaderTestWorld();
        }

        [TestCase(ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey)]
        [TestCase(GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey)]
        [TestCase(TrainPlatformTransferStateDetail.BlockStateDetailKey)]
        [TestCase(CleanRoomOperabilityStateDetail.BlockStateDetailKey)]
        public void 画面を開いた人にだけ届き開いた時点は変化が無くても現在値が届き閉じたら止まる(string key)
        {
            var pos = PositionOf(key);
            var notifications = CountNotifications(pos);

            // 開く前: 状態が変わっても誰にも届かない
            // Before opening: a changed state reaches nobody
            ChangeStateAndSettle(key);
            Assert.Greater(notifications.Value, 0, "the state actually changed");
            Assert.IsFalse(Received(_world.Open, pos, key) || Received(_world.Other, pos, key), "no one gets the item before opening");

            // 開いたtick: 状態は変わらないが、開いた人にだけ今の値が届く
            // The opening tick: the state does not change, yet the current value reaches only the opener
            var beforeOpen = notifications.Value;
            _world.SetScreenOpen(OpenPlayerId, pos, true);
            AdvanceTicks(1);
            Assert.AreEqual(beforeOpen, notifications.Value, "nothing changed during the opening tick");
            var opened = StatesOf(_world.Open);
            CollectionAssert.AreEqual(CurrentValue(pos, key), EventTestUtil.MergeBlockStates(opened, pos)[key]);
            Assert.IsTrue(opened.Where(state => (Vector3Int)state.Position == pos).All(state => state.Kind == BlockStateMessageKind.OpenScreen));
            Assert.IsFalse(Received(_world.Other, pos, key), "other players get nothing at open time");

            // 開いている間: 変わった値が開いた人にだけ届く
            // While open: changed values reach only the opener
            ChangeStateAndSettle(key);
            CollectionAssert.AreEqual(CurrentValue(pos, key), EventTestUtil.MergeBlockStates(StatesOf(_world.Open), pos)[key]);
            Assert.IsFalse(Received(_world.Other, pos, key), "other players get nothing while open");

            // 閉じた後: 変わっても届かない
            // After closing: changes no longer arrive
            _world.SetScreenOpen(OpenPlayerId, pos, false);
            var beforeClosedChange = notifications.Value;
            ChangeStateAndSettle(key);
            Assert.Greater(notifications.Value, beforeClosedChange, "the state changed after closing");
            Assert.IsFalse(Received(_world.Open, pos, key) || Received(_world.Other, pos, key), "nothing after the screen closed");
        }

        private static Vector3Int PositionOf(string key)
        {
            return key switch
            {
                ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey => ElectricToGearPos,
                GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey => GearToElectricPos,
                TrainPlatformTransferStateDetail.BlockStateDetailKey => PlatformPos,
                _ => CleanRoomMachinePos,
            };
        }

        // キーごとに、その項目の値を本物の操作で変え、変化が落ち着くまでtickを進める
        // Changes the item's value through a real operation per key, then advances ticks until it settles
        private void ChangeStateAndSettle(string key)
        {
            var block = ServerContext.WorldBlockDatastore.GetOriginPosBlock(PositionOf(key)).Block;
            switch (key)
            {
                case ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey:
                    var generator = block.GetComponent<ElectricToGearGeneratorComponent>();
                    generator.SetSelectedMode(generator.SelectedIndex == 0 ? 1 : 0);
                    break;
                case GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey:
                    var isDriving = !Mathf.Approximately(_world.GearDrive.GenerateRpm.AsPrimitive(), 0f);
                    _world.GearDrive.SetGenerateRpm(isDriving ? 0f : _world.GearDriveRatedRpm);
                    break;
                case TrainPlatformTransferStateDetail.BlockStateDetailKey:
                    var transfer = block.GetComponent<TrainPlatformTransferComponent>();
                    transfer.SetMode(transfer.Mode == TrainPlatformTransferComponent.TransferMode.LoadToTrain ? TrainPlatformTransferComponent.TransferMode.UnloadToPlatform : TrainPlatformTransferComponent.TransferMode.LoadToTrain);
                    break;
                default:
                    var operability = block.GetComponent<CleanRoomOperabilityStateComponent>();
                    operability.SetOperability(operability.Operability == CleanRoomOperability.Operable ? CleanRoomOperability.ClassOut : CleanRoomOperability.Operable);
                    break;
            }
            AdvanceTicks(SettleTicks);
        }
    }
}
