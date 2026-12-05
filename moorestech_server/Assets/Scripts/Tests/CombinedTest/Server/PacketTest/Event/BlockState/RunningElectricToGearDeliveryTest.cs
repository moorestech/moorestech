using System.Linq;
using Game.Block.Blocks.ElectricToGear;
using NUnit.Framework;
using UnityEngine;
using static Tests.CombinedTest.Server.PacketTest.Event.ScreenOnlyReaderTestWorld;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 稼働中は毎tick通知する回転生成機の状態が、開いている人にだけ届き、誰も開いていなければ全員向けにも流れないことを確かめる(ADR 0109)
    // Verifies the state of a running electric-to-gear generator, which notifies every tick, reaches only open screens and never floods the broadcast when nobody has it open (ADR 0109)
    public class RunningElectricToGearDeliveryTest
    {
        private const string Key = ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey;
        private ScreenOnlyReaderTestWorld _world;

        [SetUp]
        public void SetUp()
        {
            _world = new ScreenOnlyReaderTestWorld();
        }

        [Test]
        public void 稼働中の回転生成機も誰も開いていなければ全員向けの束に1件も載らない()
        {
            var notifications = CountNotifications(RunningElectricToGearPos);
            AdvanceTicks(10);

            // 回り続けて毎tick通知しているのに、どのプレイヤーにもこの座標の状態は1件も届かない
            // Although it keeps running and notifying every tick, no player gets a single state for this position
            Assert.GreaterOrEqual(notifications.Value, 10, "the generator is actually running and notifying every tick");
            var delivered = StatesOf(_world.Open).Concat(StatesOf(_world.Other));
            Assert.IsFalse(delivered.Any(state => (Vector3Int)state.Position == RunningElectricToGearPos));
        }

        [Test]
        public void 同じ機械を2人が開き片方が閉じても残った人には届き続ける()
        {
            _world.SetScreenOpen(OpenPlayerId, RunningElectricToGearPos, true);
            _world.SetScreenOpen(OtherPlayerId, RunningElectricToGearPos, true);
            AdvanceTicks(1);
            Assert.IsTrue(Received(_world.Open, RunningElectricToGearPos, Key));
            Assert.IsTrue(Received(_world.Other, RunningElectricToGearPos, Key));

            // 片方が閉じた後も回り続けるので、残った人には毎tick届く
            // It keeps running after one player closes, so the remaining player keeps receiving every tick
            _world.SetScreenOpen(OpenPlayerId, RunningElectricToGearPos, false);
            AdvanceTicks(3);
            Assert.IsFalse(Received(_world.Open, RunningElectricToGearPos, Key), "the player who closed gets nothing");
            Assert.IsTrue(Received(_world.Other, RunningElectricToGearPos, Key), "the player still open keeps receiving");
        }
    }
}
