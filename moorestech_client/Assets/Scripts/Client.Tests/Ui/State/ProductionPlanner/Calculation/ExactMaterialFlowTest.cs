using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ExactMaterialFlowTest
    {
        [Test]
        public void 近似基底で誤って棄却した三品目の実現可能な収支を解く()
        {
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 1d, Array.Empty<MaterialAmount>(), new[] { Amount(Dust, 5), Amount(Slag, 13), Amount(Ingot, 13) }),
                BuildRecipe(SmeltRecipe, Furnace, 1d, Array.Empty<MaterialAmount>(), new[] { Amount(Dust, 10), Amount(Slag, 12), Amount(Ingot, 5) }),
            }, Array.Empty<ProductionSource>());
            var plan = MakePlan(new[] { Target(Dust, 1.5), Target(Slag, 2.5), Target(Ingot, 1.8) });
            var solution = DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan));

            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            var first = solution.RunRate.TryGetValue(Dust, out var dust) ? dust : 0d;
            var second = solution.RunRate.TryGetValue(Slag, out var slag) ? slag : 0d;
            Assert.GreaterOrEqual(first, 0d);
            Assert.GreaterOrEqual(second, 0d);
            Assert.GreaterOrEqual(first * 5 + second * 10, 1.5d);
            Assert.GreaterOrEqual(first * 13 + second * 12, 2.5d);
            Assert.GreaterOrEqual(first * 13 + second * 5, 1.8d);
        }

        [TestCase(false, 70d)]
        [TestCase(true, 100d)]
        public void 同数加工の端数を後続工程へ持ち込まず本当の直上と区別する(bool above, double watts)
        {
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 0.95d, Array.Empty<MaterialAmount>(), new[] { Amount(Dust, 2), Amount(Slag, 3) }),
                BuildRecipe(SmeltRecipe, Furnace, 0.95d, Array.Empty<MaterialAmount>(), new[] { Amount(Dust, 1), Amount(Slag, 5) }),
                BuildRecipe(SplitRecipe, NewFurnace, 0.95d, new[] { Amount(Slag, 29) }, new[] { Amount(Ingot, 29) }),
            }, Array.Empty<ProductionSource>());
            var quantity = above ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(480d) + 1) : 480d;
            var plan = MakePlan(new[] { Target(Dust, 180), Target(Ingot, quantity) });
            var result = ProductionPlanCalculator.Calculate(catalog, plan);

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Slag, out var slag));
            Assert.AreEqual(quantity, slag.DemandPerMinute);
            Assert.AreEqual(quantity, result.Edges.Single(edge => edge.From.Equals(Slag) && edge.To.Equals(Ingot)).PerMinute);
            Assert.AreEqual(watts, result.Power.ElectricWatts);
        }

        [TestCase(0.00002d)]
        [TestCase(0.000001d)]
        [TestCase(0.00000001d)]
        public void 循環する大量の投入に埋もれる不足は稼働回数が一致しても未収束になる(double shortage)
        {
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 1d, new[] { Amount(Slag, 1e9) }, new[] { Amount(Dust, 1e9), Amount(Ingot, 1) }),
                BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Dust, 1e9) }, new[] { Amount(Slag, 1e9) }),
            }, Array.Empty<ProductionSource>());
            var plan = MakePlan(new[] { Target(Dust, shortage), Target(Ingot, 60d) });

            Assert.AreEqual(DemandSolveStatus.NotConverged, ProductionPlanCalculator.Calculate(catalog, plan).Status);
        }

        private static ProductionPlanSnapshot MakePlan(PlanTarget[] targets)
            => Plan(targets, new[]
            {
                new PlanProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });
    }
}
