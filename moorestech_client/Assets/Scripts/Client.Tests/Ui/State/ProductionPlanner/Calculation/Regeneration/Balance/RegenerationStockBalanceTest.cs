using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    public class RegenerationStockBalanceTest
    {
        [TestCase(100, false, false)]
        [TestCase(100, true, false)]
        [TestCase(1000, true, false)]
        [TestCase(1000, true, true)]
        public void 在庫上限に近い二工程の収支が独立した再生の有無によらず成立する(int stock, bool hasIndependentRun, bool sharesFuel)
        {
            // ゼオライトの再生量に応じてシリコンの回収原料が生まれる。インゴットはその収支に依存しない
            // Zeolite regeneration drives spent silicon supply; ingot recycling is independent of both.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1), Amount(SpentZeolite, stock) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1), Amount(AirTank, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(DieRegenRecipe, NewFurnace, 5, new[] { Amount(PolySilicon, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, sharesFuel ? 2 : 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Sand, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 5, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(SplitRecipe, NewFurnace, 5, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Coal, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 5, sharesFuel ? new[] { Amount(SpentIngot, 1), Amount(RejectedWafer, 2) } : new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1) }),
            };
            var goals = new List<PlanTarget> { Target(OxygenTank, 1), Target(Zeolite, 9), Target(PolySilicon, 1) };
            if (hasIndependentRun) goals.Add(Target(Graphene, 1));
            if (sharesFuel) goals.Add(Target(AirTank, 1));
            var sources = new List<ProductionSource> { new(Miner, Stone, 60), new(Miner, Sand, 60), new(Miner, Coal, 60) };
            if (stock == 1000)
            {
                goals.Add(Target(SpentZeolite, 20));
                sources.Add(new ProductionSource(NewFurnace, SpentZeolite, 100000));
            }
            var catalog = BuildCatalog(recipes, sources.ToArray());
            var plan = Plan(goals.ToArray(), Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            if (sharesFuel) CheckLastAllocation(catalog, plan);
            if (stock == 1000)
            {
                Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
                Assert.IsInstanceOf<SourceProcess>(spent.Process);
            }
            var expected = stock == 100 ? 1001d / 101d : 9981d / 1001d;
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(expected, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe))).ProducedPerMinute);
            Assert.AreEqual(sharesFuel ? 11983d / 1001d : expected, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(PolySilicon, WaferRegenRecipe))).ProducedPerMinute);
            if (hasIndependentRun)
            {
                Assert.AreEqual(1d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(Ingot, RegenRecipe))).ProducedPerMinute);
                Assert.AreEqual(0d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Standard(Ingot))).ProducedPerMinute);
            }
        }

        private static void CheckLastAllocation(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            // 通常の更新が (N=12,K=1) に達する一方、残るウェハは2枚。Nを途中まで動かすとKの分が消える
            // The ordinary update reaches N=12 and K=1 with only two wafers remaining. A partial N would starve K.
            var table = new ProcessTable(catalog, plan);
            var runs = RegenerationRuns.None;
            var demand = DemandSolver.Solve(plan.Targets, table, runs.Flows);
            for (var round = 0; round < 8; round++)
            {
                runs = RegenerationAssignment.Assign(catalog, table, demand, runs);
                demand = DemandSolver.Solve(plan.Targets, table, runs.Flows, demand.Materials);
            }
            Assert.AreEqual(12d, runs.Runs.Single(run => run.Key.Material.Equals(PolySilicon)).Runs.Runs);
            var supported = RegenerationAssignment.RecheckAtCurrentRates(catalog, table, demand, runs);
            Assert.AreEqual(1, supported.Runs.Count);
            Assert.AreEqual((Ingot, 1d), (supported.Runs[0].Key.Material, supported.Runs[0].Runs.Runs));
        }
    }
}
