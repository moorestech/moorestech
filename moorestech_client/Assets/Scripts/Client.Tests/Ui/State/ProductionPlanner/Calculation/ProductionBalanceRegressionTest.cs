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
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });
            var solution = DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan), RegenerationRuns.None.Flows);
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
            var automatic = ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, automatic.Status);
            Assert.IsTrue(automatic.Processes.Single().IsAutoCycleFallback);

            var choice = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var manual = ProductionPlanCalculator.Calculate(catalog, Plan(targets, new[] { choice }));
            Assert.AreEqual(DemandSolveStatus.Converged, manual.Status);
            Assert.IsFalse(manual.Processes.Single().IsAutoCycleFallback);
        }

        [Test]
        public void 最小の正の目標で原料と設備とベルトが消えない()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, double.Epsilon) }, Array.Empty<PlanStandardProcessSetting>()));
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

        [TestCase(false, false, 1d)]
        [TestCase(false, true, 2d)]
        [TestCase(true, false, 1d)]
        [TestCase(true, true, 2d)]
        public void 一回複数個を作る定格直上を設備と動力に反映する(bool shared, bool above, double requiredCount)
        {
            // 3個/回、加工8＋開始1tickで毎分400個。共有時は副産物が定格を決める
            // Three units per craft over nine ticks yields 400/min; the by-product sets the shared capacity.
            var capacity = 400d;
            var demand = above ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(capacity) + 1) : capacity;
            var outputs = shared ? new[] { Amount(Ingot, 1), Amount(Slag, 3) } : new[] { Amount(Ingot, 3) };
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 0.4d, new[] { Amount(Ore, 1) }, outputs);
            var catalog = BuildCatalog(new[] { recipe }, new[] { new ProductionSource(Miner, Ore, 60) });
            var targets = shared ? new[] { Target(Ingot, 1), Target(Slag, demand) } : new[] { Target(Ingot, demand) };
            var plan = Plan(targets, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var solution = DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan), RegenerationRuns.None.Flows);

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(400d / 3d, solution.RunRate[Ingot]);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var owner));
            Assert.AreEqual(requiredCount, owner.MachineCountCeiling);
            Assert.AreEqual(requiredCount * 30d, owner.Power.ElectricWatts);
            if (shared)
            {
                Assert.IsTrue(result.TryGetProcess(Slag, out var byproduct));
                Assert.AreEqual(ProcessKey.Standard(Ingot), byproduct.ModuleOwner);
                Assert.AreEqual(0d, byproduct.MachineCountCeiling);
                Assert.AreEqual(demand, solution.ByproductCredit[Slag]);
            }
        }

        [TestCase(0.4d, 3, 400d, false, 1d)]
        [TestCase(0.4d, 3, 400d, true, 2d)]
        [TestCase(0.3d, 3, 3600d, false, 7d)]
        [TestCase(0.3d, 3, 3600d, true, 8d)]
        [TestCase(0.5d, 19, 22800d, false, 11d)]
        [TestCase(0.5d, 19, 22800d, true, 12d)]
        public void 複数台の能力は一台の丸めを使わず比較する(double seconds, int output, double capacity, bool above, double expected)
        {
            var demand = above ? NextPositiveDouble(capacity) : capacity;
            var recipe = BuildRecipe(SmeltRecipe, Furnace, seconds, new[] { Amount(Ore, 1) }, new[] { Amount(Ingot, output) });
            var catalog = BuildCatalog(new[] { recipe }, new[] { new ProductionSource(Miner, Ore, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ingot, demand) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var process));
            Assert.AreEqual(expected, process.MachineCountCeiling);
            Assert.AreEqual(expected * 30d, process.Power.ElectricWatts);
        }

        [TestCase(0.3d, 3600d / 7d, false, 1d)]
        [TestCase(0.3d, 3600d / 7d, true, 2d)]
        [TestCase(0.4d, 400d, false, 1d)]
        [TestCase(0.4d, 400d, true, 2d)]
        public void 同時収支で独立工程の定格を保ち余分な副産物稼働は数える(double seconds, double capacity, bool above, double expected)
        {
            // 鉱滓の需要を満たすため、粉は目標の1/分より多い10/分を生産する
            // Dust runs at 10/min to supply slag, above its own target of 1/min.
            var recipes = new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 20d, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 1) }),
                BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Dust, 2) }, new[] { Amount(Slag, 1) }),
                BuildRecipe(SplitRecipe, Furnace, seconds, new[] { Amount(Silicon, 1) }, new[] { Amount(Ingot, 3) }),
                BuildRecipe(NewSmeltRecipe, Furnace, 1d, new[] { Amount(Ore, 1) }, new[] { Amount(Graphene, 1), Amount(Dust, 2) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60), new ProductionSource(Miner, Silicon, 60) });
            var settings = new[]
            {
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            };
            var demand = above ? NextPositiveDouble(capacity) : capacity;
            var plan = Plan(new[] { Target(Dust, 1), Target(Slag, 10), Target(Ingot, demand), Target(Graphene, 1) }, settings);
            var result = ProductionPlanCalculator.Calculate(catalog, plan);

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(expected, ingot.MachineCountCeiling);
            Assert.AreEqual(expected * 30d, ingot.Power.ElectricWatts);
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(10d, dust.ProducedPerMinute);
            Assert.AreEqual(4d, dust.MachineCountCeiling);
        }

        private static double NextPositiveDouble(double value) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + 1);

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
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanStandardProcessSetting>()));
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(requiredCount, ingot.MachineCountCeiling);
            Assert.AreEqual(requiredCount * 30d, ingot.Power.ElectricWatts);
            Assert.AreEqual(requiredCount, ((ItemBeltLoad)result.Edges.Single().Belt).Belts);

            var extraction = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ore, Demand(extractionCapacity)) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(requiredCount, extraction.Processes.Single().MachineCountCeiling);

            #region Internal

            double Demand(double capacity) => above ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(capacity) + 1) : capacity;

            #endregion
        }
    }
}
