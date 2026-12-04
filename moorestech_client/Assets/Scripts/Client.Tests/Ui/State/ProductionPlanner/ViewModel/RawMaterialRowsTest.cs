using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class RawMaterialRowsTest
    {
        [Test]
        public void 採掘と供給の素材だけを並べ加工の素材は出さない()
        {
            var supplied = new PlanStandardProcessSetting(Dust, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var plan = Plan(new[] { Target(Ingot, 30) }, new[] { supplied });
            var rows = RawMaterialRowsBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan));
            // 粉を供給にしたので鉱石は計画から外れ、原料は粉だけ
            // Dust is supplied, so ore drops out and dust is the only raw material
            Assert.AreEqual(Dust, rows.Single().Material);
            Assert.IsInstanceOf<SuppliedProcess>(rows.Single().Process.Process);
            Assert.AreEqual(15d, rows.Single().PerMinute, 1e-9);
        }

        [Test]
        public void 採掘機で取る素材は取り方つきで出る()
        {
            var plan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = RawMaterialRowsBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan));
            Assert.AreEqual(Ore, rows.Single().Material);
            Assert.IsInstanceOf<SourceProcess>(rows.Single().Process.Process);
            Assert.AreEqual(7.5d, rows.Single().PerMinute, 1e-9);
        }
    }
}
