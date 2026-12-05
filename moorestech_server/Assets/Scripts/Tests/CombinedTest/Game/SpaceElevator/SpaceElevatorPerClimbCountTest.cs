using System.Text.RegularExpressions;
using Core.Item.Interface;
using Game.Block.Blocks.SpaceElevator;
using Game.Block.Interface.State;
using Game.Context;
using NUnit.Framework;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorTestUtil;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorConnectionTest;

namespace Tests.CombinedTest.Game.SpaceElevator
{
    // 拠点の1昇降個数と積荷表レートで成果が決まる確認
    // Verifies outputs follow the base per-climb count and table rate
    public class SpaceElevatorPerClimbCountTest
    {
        [Test]
        public void 発射台の1便ぶんでは拠点は昇らない()
        {
            var satellite = ForUnitTestTier9ChainIds.GpuSatellite(2);
            var elevatorBase = SetupConnected(100f, satellite);
            Inventory(elevatorBase).SetItem(0, satellite, 1);

            RunSeconds(2.2);

            Assert.AreEqual(1, Inventory(elevatorBase).GetItem(0).Count);
            Assert.AreEqual(0, Inventory(elevatorBase).GetItem(1).Count);
            Assert.AreEqual(SpaceElevatorBaseStatus.WaitingSatellite, ReadDetail(elevatorBase).Status);
        }

        [Test]
        public void 拠点の1回ぶんを運び単位数ぶんの成果が出る()
        {
            var satellite = ForUnitTestTier9ChainIds.GpuSatellite(2);
            var elevatorBase = SetupConnected(100f, satellite);
            Inventory(elevatorBase).SetItem(0, satellite, 2);

            RunSeconds(2.2);

            // 2個÷単位1×20=40
            // 2 items / unit 1 x 20 = 40
            Assert.AreEqual(0, Inventory(elevatorBase).GetItem(0).Count);
            Assert.AreEqual(ForUnitTestItemId.ComputeDataId, Inventory(elevatorBase).GetItem(1).Id);
            Assert.AreEqual(40, Inventory(elevatorBase).GetItem(1).Count);
        }

        [Test]
        public void 一回ぶんに満たない旧セーブの便も単位の倍数ならロード後そのまま昇る()
        {
            // 衛星Lv2は単位1・1回2個。1回の個数を増やす前のセーブを模して1個で昇降中にする
            // Satellite Lv2 is unit 1 with 2 per climb; mimic a save from before the count grew by climbing with 1
            CreateServer();
            var satellite = ForUnitTestTier9ChainIds.GpuSatellite(2);
            var elevatorBase = PlaceBase(Vector3Int.zero, satellite);
            var save = new SpaceElevatorClimberSaveJsonObject { IsConnected = true, ClimbingSatellite = new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.Create(satellite, 1)), RemainingClimbSeconds = 1 };

            LogAssert.Expect(LogType.Warning, new Regex("交換の単位の倍数なのでそのまま昇らせます"));
            var climber = LoadClimber(elevatorBase, save);

            // 取り消さず1個のまま昇り続け、入口へは何も戻らない
            // The climb is kept with 1 item and nothing returns to the inlet
            Assert.AreEqual(1, climber.GetRefundItems().Count);
            Assert.AreEqual(1, climber.GetRefundItems()[0].Count);
            Assert.AreEqual(0, Inventory(elevatorBase).GetItem(0).Count);
        }
    }
}
