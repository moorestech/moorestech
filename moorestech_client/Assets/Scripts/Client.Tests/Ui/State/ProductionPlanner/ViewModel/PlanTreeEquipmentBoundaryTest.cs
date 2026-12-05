using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public sealed class PlanTreeEquipmentBoundaryTest
    {
        [TestCase(133.33333333333334d, 1)]
        [TestCase(133.33333333333337d, 2)]
        public void 採掘機の表現可能な定格と直上を合算とツリーで同じ台数にする(double target, int machines)
        {
            // 9 tick に1個の採掘機は、定格1200/9を同じ方法で比較する
            // For a miner yielding one item per nine ticks, compare capacity 1200/9 the same way in both views.
            var source = new ProductionSource(Miner, Ore, 1200d, 9d);
            var plan = Plan(new[] { Target(Ore, target) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(BuildCatalog(Array.Empty<ProductionRecipe>(), new[] { source }), plan);
            var process = MergedListRowsBuilder.Build(result).Single().Process;
            var branch = PlanTreeBuilder.Build(result, plan.Targets, out _).Single();
            Assert.AreEqual(machines, process.MachineCountCeiling, "合算");
            Assert.AreEqual(machines, ProcessMachineMath.Ceiling(branch.MachineCount), "ツリー");
        }

        [TestCase(false, 25.71428571428571d, 1)]
        [TestCase(false, 25.714285714285715d, 2)]
        [TestCase(true, 25.71428571428571d, 1)]
        [TestCase(true, 25.714285714285715d, 2)]
        public void 合算とツリーは丸め前の素材需要で定格の境界を区別する(bool useMiner, double target, int machines)
        {
            // 7/3 倍後の需要は定格60のすぐ上下。上側も表示用doubleでは60になる
            // Demand after scaling by 7/3 lies just on either side of 60; the upper value also displays as 60.
            var consumer = BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Dust, 7) }, new[] { Amount(Ingot, 3) });
            var supplier = BuildRecipe(CrushRecipe, Crusher, 0.95d, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1) });
            var recipes = useMiner ? new[] { consumer } : new[] { consumer, supplier };
            var source = new ProductionSource(Miner, useMiner ? Dust : Ore, 60d);
            var plan = Plan(new[] { Target(Ingot, target) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(BuildCatalog(recipes, new[] { source }), plan);
            var process = MergedListRowsBuilder.Build(result).Single(row => row.Material.Equals(Dust)).Process;
            var branch = PlanTreeBuilder.Build(result, plan.Targets, out _).Single(row => row.Material.Equals(Dust));
            Assert.AreEqual(machines, process.MachineCountCeiling, "合算");
            Assert.AreEqual(machines, ProcessMachineMath.Ceiling(branch.MachineCount), "ツリー");
        }
    }
}
