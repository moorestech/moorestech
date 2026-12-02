using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public sealed class ProductionBalanceRegressionTest
    {
        [Test]
        public void 相互の副産物が稼働停止を往復しても両方の正味需要を満たす()
        {
            var recipes = new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 1d, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 1) }),
                BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Silicon, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60), new ProductionSource(Miner, Silicon, 60) });
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 10) }, new[]
            {
                new PlanProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });
            var solution = DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan));
            var result = ProductionPlanCalculator.Calculate(catalog, plan);

            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.IsTrue(solution.RunRate.Values.All(rate => rate >= 0d));
            Assert.AreEqual(10d, solution.RunRate.Where(entry => entry.Key.Equals(Ore) || entry.Key.Equals(Silicon)).Sum(entry => entry.Value), 1e-9);
            foreach (var material in new[] { Dust, Slag })
            {
                Assert.IsTrue(result.TryGetProcess(material, out var process));
                var credit = solution.ByproductCredit.TryGetValue(material, out var byproduct) ? byproduct : 0d;
                Assert.AreEqual(10d, process.ProducedPerMinute + credit, 1e-9);
            }
        }

        [Test]
        public void 自動候補がすべて循環する場合は数値が収束しても仮選定になる()
        {
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Ingot, 1) }, new[] { Amount(Ingot, 2) });
            var catalog = BuildCatalog(new[] { recipe }, Array.Empty<ProductionSource>());
            var targets = new[] { Target(Ingot, 10d) };
            var automatic = ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, automatic.Status);
            Assert.IsTrue(automatic.Processes.Single().IsAutoCycleFallback);

            var choice = new PlanProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var manual = ProductionPlanCalculator.Calculate(catalog, Plan(targets, new[] { choice }));
            Assert.AreEqual(DemandSolveStatus.Converged, manual.Status);
            Assert.IsFalse(manual.Processes.Single().IsAutoCycleFallback);
        }

        [Test]
        public void 最小の正の目標で原料と設備とベルトが消えない()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, double.Epsilon) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(3, result.Processes.Count);
            foreach (var process in result.Processes)
            {
                Assert.Greater(process.DemandPerMinute, 0d);
                Assert.AreEqual(1d, process.MachineCountCeiling);
            }
            Assert.AreEqual(2, result.Edges.Count);
            foreach (var edge in result.Edges)
            {
                Assert.Greater(edge.PerMinute, 0d);
                Assert.AreEqual(1d, ((ItemBeltLoad)edge.Belt).Belts);
            }
        }

        [TestCase(false, 1d)]
        [TestCase(true, 2d)]
        public void 定格ちょうどと直上を加工採取ベルトで区別する(bool above, double requiredCount)
        {
            const double extractionCapacity = 60d;
            var craftCapacity = 1200d / 21d;
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Ore, 1) }, new[] { Amount(Ingot, 1) });
            var catalog = new ProductionCatalog(new[] { recipe }, new[] { new ProductionSource(Miner, Ore, extractionCapacity) },
                new[] { Belt(1, 0, craftCapacity) }, Array.Empty<ProductionModule>(), 1, Array.Empty<Guid>());
            var targets = new[] { Target(Ingot, Demand(craftCapacity)) };
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanProcessSetting>()));
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(requiredCount, ingot.MachineCountCeiling);
            Assert.AreEqual(requiredCount * 30d, ingot.Power.ElectricWatts);
            Assert.AreEqual(requiredCount, ((ItemBeltLoad)result.Edges.Single().Belt).Belts);

            var extraction = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ore, Demand(extractionCapacity)) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(requiredCount, extraction.Processes.Single().MachineCountCeiling);

            #region Internal

            double Demand(double capacity) => above ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(capacity) + 1) : capacity;

            #endregion
        }
    }
}
