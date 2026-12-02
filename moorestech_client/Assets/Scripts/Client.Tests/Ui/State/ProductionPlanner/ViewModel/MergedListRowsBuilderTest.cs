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
            // インゴット 30/分: 炉 2 台・粉砕機 0.5→1 台・採掘機 0.125→1 台
            // Ingot 30/min: 2 furnaces, crusher 0.5→1, miner 0.125→1
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>()));
            var rows = MergedListRowsBuilder.Build(result);
            Assert.AreEqual(Ingot, rows[0].Material);
            CollectionAssert.AreEquivalent(new[] { Ingot, Dust, Ore }, rows.Select(r => r.Material));
            Assert.AreEqual(4, MergedListRowsBuilder.TotalMachines(rows));
        }
    }
}
