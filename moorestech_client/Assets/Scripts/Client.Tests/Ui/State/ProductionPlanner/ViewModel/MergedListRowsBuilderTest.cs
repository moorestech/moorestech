using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class MergedListRowsBuilderTest
    {
        [Test]
        public void 目標が先頭で合計台数は切り上げた台数の和()
        {
            // インゴット 30/分: 炉 3 台・粉砕機 0.50625→1 台・採掘機 0.125→1 台
            // Ingot 30/min: 3 furnaces, crusher 0.50625→1, miner 0.125→1
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>()));
            var rows = MergedListRowsBuilder.Build(result);
            Assert.AreEqual(Ingot, rows[0].Material);
            CollectionAssert.AreEquivalent(new[] { Ingot, Dust, Ore }, rows.Select(r => r.Material));
            Assert.AreEqual(5, MergedListRowsBuilder.TotalMachines(rows));
        }

        [Test]
        public void 同じレシピの複数の出力は持ち主だけが台数と電力を持つ()
        {
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(Splitter(), plan);
            var rows = MergedListRowsBuilder.Build(result);
            var owner = rows.Single(row => row.Material.Equals(Dust)).Process;
            var coproduct = rows.Single(row => row.Material.Equals(Slag)).Process;
            Assert.Greater(owner.MachineCountCeiling, 0);
            Assert.Greater(owner.Power.ElectricWatts, 0d);
            Assert.AreEqual(0, coproduct.MachineCountCeiling);
            Assert.AreEqual(0d, coproduct.Power.ElectricWatts);
            Assert.AreEqual(owner.MachineCountCeiling + 1, MergedListRowsBuilder.TotalMachines(rows));
        }
    }
}
