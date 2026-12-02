using System.Linq;
using Client.Ui.State.BlockInventory.Special.Cargo;
using Core.Master;
using Game.Block.Blocks.SpaceElevator;
using Game.Block.Interface.Component;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.BlockInventory.Special.Cargo
{
    /// <summary>
    /// 積荷の選択肢が打ち上げ口ごとの1回の個数を使い、成果を積荷表のレートで掛けることを実マスタで確かめる（L0）
    /// Verifies against the real master that cargo choices use each launch site's per-trip count and scale outcomes by the table's rate (L0)
    /// </summary>
    public class OrbitalCargoCatalogTest
    {
        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 同じ積荷でも発射台は1便の個数拠点は1回の昇降の個数で成果を掛ける()
        {
            // テスト用マスタでは衛星Lv2（単位1・計算データ20）を発射台は1個、拠点は2個運ぶ
            // In the test master, satellite Lv2 (unit 1, 20 compute data) rides the pad as 1 and the base as 2
            var satelliteLv2 = ForUnitTestTier9ChainIds.GpuSatellite(2);
            var padParam = (RocketLaunchPadBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.RocketLaunchPadId).BlockParam;
            var baseParam = (SpaceElevatorBaseBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestSpaceElevatorBase).BlockParam;

            var padChoice = OrbitalCargoCatalog.ForCarried(new RocketLaunchPadSlotLayout(padParam).Payloads.Select(payload => new OrbitalPayloadTripCount(payload.ItemId, payload.Count)).ToList()).Single(choice => choice.PayloadItemId == satelliteLv2);
            var baseChoice = OrbitalCargoCatalog.ForCarried(SpaceElevatorBaseInventoryComponent.GetCarriedPayloads(baseParam)).Single(choice => choice.PayloadItemId == satelliteLv2);

            // 発射台は1個で計算データ20、拠点は2個で計算データ40
            // The pad carries 1 for 20 compute data, the base carries 2 for 40
            Assert.AreEqual(1, padChoice.CountPerTrip);
            Assert.AreEqual(ForUnitTestItemId.ComputeDataId, padChoice.ArrivalOutputs.Single().ItemId);
            Assert.AreEqual(20, padChoice.ArrivalOutputs.Single().Count);
            Assert.AreEqual(2, baseChoice.CountPerTrip);
            Assert.AreEqual(40, baseChoice.ArrivalOutputs.Single().Count);
        }
    }
}
