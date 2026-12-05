using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProductionPlanCalculatorTest
    {
        [Test]
        public void 両方に採取手段があれば自動選定は相互変換の一方を採取に替える()
        {
            var ingotFromDust = BuildRecipe(SmeltRecipe, NewFurnace, 1, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) });
            var dustFromIngot = BuildRecipe(CrushRecipe, NewFurnace, 1, new[] { Amount(Ingot, 1) }, new[] { Amount(Dust, 1) });
            var catalog = BuildCatalog(new[] { ingotFromDust, dustFromIngot }, new[]
            {
                new Client.Ui.State.ProductionPlanner.Catalog.ProductionSource(Miner, Ingot, 60),
                new Client.Ui.State.ProductionPlanner.Catalog.ProductionSource(Miner, Dust, 60),
            });
            var plan = Plan(new[] { Target(Dust, 1), Target(Ingot, 1) }, Array.Empty<PlanStandardProcessSetting>());
            var auto = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.AreEqual(DemandSolveStatus.Converged, auto.Status);
            Assert.AreEqual(1, auto.Processes.Count(p => p.Process is SourceProcess));
            Assert.IsInstanceOf<SourceProcess>(ProcessResolver.ResolveAuto(catalog, Ingot));
            var reversed = ProductionPlanCalculator.Calculate(catalog, Plan(plan.Targets.Reverse().ToArray(), Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, reversed.Status);
            Assert.IsInstanceOf<SourceProcess>(reversed.Processes.Single(p => p.Process.Material.Equals(Ingot)).Process);
            foreach (var result in auto.Processes)
            {
                Assert.IsTrue(ProcessResolver.ResolveAuto(catalog, result.Process.Material).SameChoiceAs(result.Process));
            }

            var manual = Plan(plan.Targets, new[]
            {
                new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });
            Assert.AreEqual(DemandSolveStatus.NotConverged, ProductionPlanCalculator.Calculate(catalog, manual).Status);
        }

        [Test]
        public void 同じ素材を純増させる工程は再投入分を引いて台数を求める()
        {
            var recycle = Guid.Parse("00000000-0000-0000-0000-00000000b071");
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(recycle, NewFurnace, 3, new[] { Amount(Ingot, 99), Amount(Ore, 1) }, new[] { Amount(Ingot, 100), Amount(Ore, 1) }),
                BuildRecipe(SmeltRecipe, Furnace, 2, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) }),
            }, new[] { new Client.Ui.State.ProductionPlanner.Catalog.ProductionSource(Miner, Ore, 60) });

            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)ProcessResolver.ResolveAuto(catalog, Ingot)).Recipe.RecipeGuid);
            Assert.IsInstanceOf<LockedProcess>(ProcessResolver.Resolve(catalog, SelectRecipe(Ore)));
            var plan = Plan(new[] { Target(Ingot, 30) }, new[] { SelectRecipe(Ingot) });
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            AssertCount(result, Ingot, 1.525, 2);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(3000d, ingot.ProducedPerMinute, 1e-9);
            Assert.AreEqual(3000d, ingot.DemandPerMinute, 1e-9);
            Assert.AreEqual(2970d, result.Edges.Single(e => e.FromProcess.Material.Equals(Ingot) && e.ToProcess.Material.Equals(Ingot)).PerMinute, 1e-9);

            #region Internal

            PlanStandardProcessSetting SelectRecipe(MaterialKey material) => new(material, new ManualRecipeChoice(recycle), Array.Empty<Guid>(), ProcessEndpoint.Produce);

            #endregion
        }

        [Test]
        public void 同じレシピにまとめた副産物も再投入分を引いて稼働を共有する()
        {
            var split = BuildRecipe(SplitRecipe, Furnace, 6, new[] { Amount(Slag, 9) }, new[] { Amount(Dust, 2), Amount(Slag, 10) });
            var catalog = BuildCatalog(new[] { split }, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var solution = DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan), RegenerationRuns.None.Flows);
            var result = ProductionPlanCalculator.Calculate(catalog, plan);

            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[Dust], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(Slag));
            Assert.AreEqual(100d, solution.GrossDemand[Slag], 1e-9);
            Assert.AreEqual(100d, solution.ByproductCredit[Slag], 1e-9);
            AssertCount(result, Dust, 121d / 120d, 2);
            AssertCount(result, Slag, 0d, 0);
            Assert.AreEqual(90d, result.Edges.Single(e => e.Kind == PlanEdgeKind.Input).PerMinute, 1e-9);
            Assert.AreEqual(100d, result.Edges.Single(e => e.Kind == PlanEdgeKind.Byproduct).PerMinute, 1e-9);
        }

        [Test]
        public void 台数は小数と切り上げを持ち電力は切り上げた台数で数える()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>()));
            AssertCount(result, Ingot, 2.0125, 3);
            AssertCount(result, Dust, 0.50625, 1);
            AssertCount(result, Ore, 0.125, 1);
            // 炉 3 台 × 30 ＋ 粉砕機 1 台 × 40 ＋ 採掘機 1 台 × 50
            // Furnace 3 × 30 + crusher 1 × 40 + miner 1 × 50
            Assert.AreEqual(180d, result.Power.ElectricWatts, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot) && ingot.IsTarget);
        }

        [Test]
        public void 共通の中間素材は1工程に合算する()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30), Target(Dust, 15) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(1, result.Processes.Count(p => p.Process.Material.Equals(Dust)));
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(30d, dust.DemandPerMinute, 1e-9, "精錬の 15 と目標の 15");
        }

        [Test]
        public void 矢印ごとにベルト本数を出し液体には出さない()
        {
            var result = ProductionPlanCalculator.Calculate(WetSmeltWithSlag(), Plan(new[] { Target(Ingot, 300) }, Array.Empty<PlanStandardProcessSetting>()));
            var dustEdge = result.Edges.Single(e => e.FromProcess.Material.Equals(Dust) && e.ToProcess.Material.Equals(Ingot));
            Assert.AreEqual(150d, dustEdge.PerMinute, 1e-9);
            Assert.AreEqual(2, ((ItemBeltLoad)dustEdge.Belt).Belts, "150/分 ÷ 120/分 を切り上げ");
            Assert.IsInstanceOf<FluidLoad>(result.Edges.Single(e => e.FromProcess.Material.Equals(Water)).Belt);
            var slagEdge = result.Edges.Single(e => e.FromProcess.Material.Equals(Ingot) && e.ToProcess.Material.Equals(Slag));
            Assert.AreEqual(PlanEdgeKind.Byproduct, slagEdge.Kind);
            Assert.IsTrue(result.TryGetProcess(Slag, out var slag));
            Assert.AreEqual(150d, slag.SurplusPerMinute, 1e-9, "誰も使わない鉱滓は余剰");
        }

        [Test]
        public void ベルトの既定はsortPriority最大で計画ごとに固定できる()
        {
            var baseCatalog = OreChain();
            var slow = Belt(2, 9, 60);
            var fast = Belt(3, 1, 600);
            var catalog = WithBelts(baseCatalog, RecipesOf(), baseCatalog.SourcesFor(Ore).ToList(), new[] { fast, slow });
            var plan = Plan(new[] { Target(Ingot, 300) }, Array.Empty<PlanStandardProcessSetting>());
            Assert.AreEqual(3, ((ItemBeltLoad)ProductionPlanCalculator.Calculate(catalog, plan).Edges.Single(e => e.ToProcess.Material.Equals(Ingot)).Belt).Belts);

            var fixedPlan = new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, new FixedBeltChoice(fast.BlockGuid), plan.StandardProcesses, plan.RegenerationSettings, plan.NodePositions);
            var result = ProductionPlanCalculator.Calculate(catalog, fixedPlan);
            Assert.AreEqual(1, ((ItemBeltLoad)result.Edges.Single(e => e.ToProcess.Material.Equals(Ingot)).Belt).Belts);

            var locked = WithBelts(baseCatalog, RecipesOf(), baseCatalog.SourcesFor(Ore).ToList(), new[] { slow });
            var fallback = ProductionPlanCalculator.Calculate(locked, fixedPlan);
            var context = new Client.Ui.State.ProductionPlanner.ViewModel.PlanContext(fixedPlan, fallback, locked, null, false);
            var rows = Client.Ui.State.ProductionPlanner.ViewModel.Side.BeltChoiceRowsBuilder.Build(context);
            Assert.AreEqual(fast.BlockGuid, rows.Single(row => row.IsSelected && row.Kind == Client.Ui.State.ProductionPlanner.ViewModel.Side.BeltChoiceKind.LockedFixed).BlockGuid);
            Assert.AreEqual(3, ((ItemBeltLoad)fallback.Edges.Single(edge => edge.ToProcess.Material.Equals(Ingot)).Belt).Belts);

            #region Internal

            System.Collections.Generic.List<Client.Ui.State.ProductionPlanner.Catalog.ProductionRecipe> RecipesOf()
            {
                return baseCatalog.RecipesProducing(Dust).Concat(baseCatalog.RecipesProducing(Ingot)).ToList();
            }

            #endregion
        }

        [Test]
        public void 歯車機械は回転数ごとにトルクを合計する()
        {
            var slow = new Client.Ui.State.ProductionPlanner.Catalog.ProductionMachine(Crusher.BlockGuid, Crusher.BlockId, 0, new Client.Ui.State.ProductionPlanner.Catalog.GearPowerSpec(5, 20), 0, false);
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, slow, 1, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.MaterialAmount>(), new[] { Amount(Ore, 1) }),
                BuildRecipe(SmeltRecipe, NewFurnace, 1, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.MaterialAmount>(), new[] { Amount(Ingot, 1) }),
                BuildRecipe(SplitRecipe, NewFurnace, 1, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.MaterialAmount>(), new[] { Amount(Dust, 1) }),
            }, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ore, 1), Target(Ingot, 1), Target(Dust, 1) }, Array.Empty<PlanStandardProcessSetting>()));
            CollectionAssert.AreEqual(new[] { 20d, 100d }, result.Power.GearByRpm.Select(group => group.Rpm));
            CollectionAssert.AreEqual(new[] { 5d, 20d }, result.Power.GearByRpm.Select(group => group.Torque));
            Assert.AreEqual(2100d, result.Power.GearPower, 1e-9);
        }

        [Test]
        public void 未収束は状態で返し台数は打ち切り時点の値()
        {
            var result = ProductionPlanCalculator.Calculate(DivergentCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.NotConverged, result.Status);
            AssertCount(result, Ingot, 1050d / 60d, 18);
        }

        private static void AssertCount(ProductionPlanResult result, MaterialKey material, double expected, int ceiling)
        {
            Assert.IsTrue(result.TryGetProcess(material, out var process), material.ToString());
            Assert.AreEqual(expected, process.MachineCount, 1e-9, material.ToString());
            Assert.AreEqual(ceiling, process.MachineCountCeiling, material.ToString());
        }
    }
}
