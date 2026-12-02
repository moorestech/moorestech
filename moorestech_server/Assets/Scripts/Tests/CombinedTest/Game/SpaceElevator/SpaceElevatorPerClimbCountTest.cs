using Game.Block.Interface.State;
using NUnit.Framework;
using Tests.Module.TestMod;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorTestUtil;
using static Tests.CombinedTest.Game.SpaceElevator.SpaceElevatorConnectionTest;

namespace Tests.CombinedTest.Game.SpaceElevator
{
    // 1回の昇降の個数は拠点が持ち、成果は積荷表のレートで掛ける。衛星Lv2は単位1・計算データ20で、発射台は1個・拠点は2個運ぶ
    // The base owns the per-climb count and outputs scale by the table's rate; satellite Lv2 is unit 1 for 20 compute data, 1 per pad launch and 2 per climb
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

            // 2個 ÷ 単位1 × 計算データ20 = 40
            // 2 items / unit 1 × 20 compute data = 40
            Assert.AreEqual(0, Inventory(elevatorBase).GetItem(0).Count);
            Assert.AreEqual(ForUnitTestItemId.ComputeDataId, Inventory(elevatorBase).GetItem(1).Id);
            Assert.AreEqual(40, Inventory(elevatorBase).GetItem(1).Count);
        }
    }
}
