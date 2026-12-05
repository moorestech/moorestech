using System.Linq;
using Game.Block.Blocks.ElectricToGear;
using MessagePack;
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
            // 開いた直後の最新値は、歯車tickで残量を使い切っても満充電を示す
            // The latest value on open reports a full charge even after the gear tick drains the battery
            _world.SetScreenOpen(OpenPlayerId, RunningElectricToGearPos, true);
            _world.SetScreenOpen(OtherPlayerId, RunningElectricToGearPos, true);
            AdvanceTicks(1);
            AssertLatestChargeIsFull(_world.Open);
            AssertLatestChargeIsFull(_world.Other);

            // 片方が閉じた後も、開いたままの人に届く最後の値は満充電
            // After one player closes, the last value delivered to the remaining player still shows a full charge
            _world.SetScreenOpen(OpenPlayerId, RunningElectricToGearPos, false);
            AdvanceTicks(3);
            Assert.IsFalse(Received(_world.Open, RunningElectricToGearPos, Key), "the player who closed gets nothing");
            AssertLatestChargeIsFull(_world.Other);

            #region Internal

            void AssertLatestChargeIsFull(CapturedEventSink sink)
            {
                var merged = EventTestUtil.MergeBlockStates(StatesOf(sink), RunningElectricToGearPos);
                Assert.IsTrue(merged.TryGetValue(Key, out var payload), "the player with the screen open receives the generator state");
                var detail = MessagePackSerializer.Deserialize<ElectricToGearGeneratorBlockStateDetail>(payload);
                Assert.AreEqual(1f, detail.ElectricFulfillmentRate, 0.001f, "the last delivered charge rate is full");
            }

            #endregion
        }
    }
}
