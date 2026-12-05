using System.Linq;
using Client.Ui.State.BlockInventory.Special.Cargo;
using Core.Master;
using Game.Block.Interface.Component;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.BlockInventory.Special.Cargo
{
    /// <summary>
    /// 選択肢の個数と成果が積荷表レートに従う確認（L0）
    /// Verifies choice counts and outcomes follow the payload table rate (L0)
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
            var satelliteLv2 = ForUnitTestTier9ChainIds.GpuSatellite(2);
            var padParam = (RocketLaunchPadBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.RocketLaunchPadId).BlockParam;
            var baseParam = (SpaceElevatorBaseBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestSpaceElevatorBase).BlockParam;

            var padChoice = OrbitalCargoCatalog.ForCarried(new RocketLaunchPadSlotLayout(padParam).CarriedPayloads).Single(choice => choice.PayloadItemId == satelliteLv2);
            var baseChoice = OrbitalCargoCatalog.ForCarried(SpaceElevatorCarriedPayloads.Get(baseParam)).Single(choice => choice.PayloadItemId == satelliteLv2);

            // 発射台1個=20、拠点2個=40
            // Pad 1 item = 20, base 2 items = 40
            Assert.AreEqual(1, padChoice.CountPerTrip);
            Assert.AreEqual(ForUnitTestItemId.ComputeDataId, padChoice.ArrivalOutputs.Single().ItemId);
            Assert.AreEqual(20, padChoice.ArrivalOutputs.Single().Count);
            Assert.AreEqual(2, baseChoice.CountPerTrip);
            Assert.AreEqual(40, baseChoice.ArrivalOutputs.Single().Count);
        }
    }
}
