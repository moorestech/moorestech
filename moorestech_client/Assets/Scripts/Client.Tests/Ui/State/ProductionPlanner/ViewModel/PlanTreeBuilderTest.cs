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
    public class PlanTreeBuilderTest
    {
        [Test]
        public void 加工比が二段で打ち消し合う枝の鉱石六十個は採掘機一台になる()
        {
            var first = BuildRecipe(CrushRecipe, Crusher, 1, new[] { Amount(Ore, 29) }, new[] { Amount(Dust, 1) });
            var second = BuildRecipe(SmeltRecipe, Furnace, 1, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 29) });
            var catalog = BuildCatalog(new[] { first, second }, new[] { new ProductionSource(Miner, Ore, 60) });
            var plan = Plan(new[] { Target(Ingot, 60), Target(Dust, 1) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(catalog, plan), plan.Targets, out _);
            var ore = rows.Single(row => row.Depth == 2 && row.Material.Equals(Ore));
            Assert.AreEqual(60d, ore.PerMinute);
            Assert.AreEqual(1d, ProcessMachineMath.Ceiling(ore.MachineCount));
        }

        [Test]
        public void 自工程の副産物で賄う再投入には外部の採掘機を割り当てない()
        {
            var recipe = BuildRecipe(SplitRecipe, Crusher, 1, new[] { Amount(Ore, 1), Amount(Slag, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 2) });
            var sources = new[] { new ProductionSource(Miner, Ore, 60), new ProductionSource(Miner, Slag, 1) };
            var settings = new[]
            {
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(SplitRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualSourceChoice(Miner.BlockGuid), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            };
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, settings);
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(BuildCatalog(new[] { recipe }, sources), plan), plan.Targets, out _);
            var slag = rows.Where(row => row.Material.Equals(Slag)).ToArray();
            Assert.AreEqual(10d, slag.Single(row => row.Depth == 0).MachineCount);
            Assert.AreEqual(2, slag.Count(row => row.Depth > 0));
            Assert.IsTrue(slag.Where(row => row.Depth > 0).All(row => row.IsCycle && row.PerMinute == 10d && row.MachineCount == 0d));
        }

        [Test]
        public void 自工程の副産物で足りない再投入だけ外部の採掘に頼る()
        {
            var recipe = BuildRecipe(SplitRecipe, Crusher, 1, new[] { Amount(Slag, 2) }, new[] { Amount(Dust, 1), Amount(Slag, 1) });
            var sources = new[] { new ProductionSource(Miner, Slag, 1) };
            var settings = new[]
            {
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(SplitRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualSourceChoice(Miner.BlockGuid), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            };
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, settings);
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(BuildCatalog(new[] { recipe }, sources), plan), plan.Targets, out _);
            var inputs = rows.Where(row => row.Depth == 1 && row.Material.Equals(Slag)).ToArray();
            Assert.AreEqual(10d, inputs.Single(row => row.IsRecycled).PerMinute);
            Assert.AreEqual(0d, inputs.Single(row => row.IsRecycled).MachineCount);
            Assert.AreEqual(10d, inputs.Single(row => !row.IsRecycled).PerMinute);
            Assert.AreEqual(10d, inputs.Single(row => !row.IsRecycled).MachineCount);
        }

        [Test]
        public void 最小正量でも液体の原料とポンプ一台を表示する()
        {
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 1, new[] { Amount(Water, 0.25d) }, new[] { Amount(Ingot, 1) });
            var catalog = BuildCatalog(new[] { recipe }, new[] { new ProductionSource(Pump, Water, 1) });
            var plan = Plan(new[] { Target(Ingot, double.Epsilon) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(catalog, plan), plan.Targets, out _);
            var water = rows.Single(row => row.Material.Equals(Water));
            Assert.AreEqual(double.Epsilon, water.PerMinute);
            Assert.AreEqual(1d, ProcessMachineMath.Ceiling(water.MachineCount));
        }

        [Test]
        public void 毎分七十九個を二枝に分けても六十個の子行は採掘機一台になる()
        {
            var first = BuildRecipe(CrushRecipe, Crusher, 1, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1) });
            var second = BuildRecipe(SmeltRecipe, Furnace, 1, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) });
            var catalog = BuildCatalog(new[] { first, second }, new[] { new ProductionSource(Miner, Ore, 60) });
            var plan = Plan(new[] { Target(Dust, 60), Target(Ingot, 19) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(catalog, plan), plan.Targets, out _);
            var ore = rows.Single(row => row.Depth == 1 && row.Material.Equals(Ore));
            Assert.AreEqual(60d, ore.PerMinute);
            Assert.AreEqual(1d, ore.MachineCount);
        }

        [Test]
        public void 自己投入する副産物の目標から正味出力に必要な鉱石と再投入量をたどる()
        {
            var recipe = BuildRecipe(SplitRecipe, Crusher, 1, new[] { Amount(Ore, 1), Amount(Slag, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 2) });
            var catalog = BuildCatalog(new[] { recipe }, new[] { new ProductionSource(Miner, Ore, 60) });
            var settings = new[] { Dust, Slag }.Select(item => new PlanStandardProcessSetting(item, new ManualRecipeChoice(SplitRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce)).ToArray();
            var plan = Plan(new[] { Target(Dust, 1), Target(Slag, 10) }, settings);
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(catalog, plan), plan.Targets, out _);
            var branch = rows.SkipWhile(row => row.Depth != 0 || !row.Material.Equals(Slag)).ToArray();
            Assert.AreEqual(10d, branch.Single(row => row.Material.Equals(Ore)).PerMinute);
            Assert.AreEqual(10d, branch.Single(row => row.IsCycle).PerMinute);
        }

        [Test]
        public void 自己投入を除いた目標の稼働に必要な原料をすべてたどる()
        {
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Ingot, 1), Amount(Ore, 1) }, new[] { Amount(Ingot, 2) });
            var catalog = BuildCatalog(new[] { recipe }, new[] { new Client.Ui.State.ProductionPlanner.Catalog.ProductionSource(Miner, Ore, 60d) });
            var plan = Plan(new[] { Target(Ingot, 10d) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(catalog, plan), plan.Targets, out _);
            Assert.AreEqual(10d, rows.Single(row => row.Material.Equals(Ore)).PerMinute);
            Assert.AreEqual(10d, rows.Single(row => row.IsCycle).PerMinute);
        }

        [Test]
        public void 枝の採掘量が定格なら一台と表示する()
        {
            var plan = Plan(new[] { Target(Ore, 60d), Target(Dust, 4d) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan), plan.Targets, out _);
            Assert.AreEqual(1d, rows.Single(row => row.Depth == 0 && row.Material.Equals(Ore)).MachineCount);
        }

        [Test]
        public void 目標から原料まで字下げでたどる()
        {
            var plan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan), plan.Targets, out _);
            CollectionAssert.AreEqual(new[] { Ingot, Dust, Ore }, rows.Select(r => r.Material));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, rows.Select(r => r.Depth));
            Assert.AreEqual(15d, rows[1].PerMinute, 1e-9);
            Assert.AreEqual(0.50625d, rows[1].MachineCount, 1e-9);
            Assert.IsFalse(rows[1].HasNextSibling, "一人っ子は └");
        }

        [Test]
        public void 同じ素材を2つの目標が使えば使い先ごとに行を分けその分の台数を出す()
        {
            // 粉 15/分（インゴット用）と粉 30/分（目標）: 粉砕機は合計 1.51875 台、インゴット側の行は 0.50625 台
            // Dust 15/min for ingot and dust 30/min as a target: 1.51875 crushers total, 0.50625 on the ingot row
            var plan = Plan(new[] { Target(Ingot, 30), Target(Dust, 30) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan), plan.Targets, out _);
            var dustRows = rows.Where(r => r.Material.Equals(Dust)).ToList();
            Assert.AreEqual(2, dustRows.Count);
            Assert.AreEqual(0.50625d, dustRows.Single(r => r.Depth == 1).MachineCount, 1e-9);
            Assert.AreEqual(1.0125d, dustRows.Single(r => r.Depth == 0).MachineCount, 1e-9);
        }

        [Test]
        public void 循環はたどりかけた素材で止めて印を付ける()
        {
            var plan = Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(TankCycle(), plan), plan.Targets, out _);
            Assert.AreEqual(EmptyTank, rows.Single(r => r.IsCycle).Material);
            Assert.LessOrEqual(rows.Count, PlanTreeBuilder.MaxRows);
        }

        [Test]
        public void 四百行を超える行があるときだけ打ち切りを知らせる()
        {
            var plan = Plan(new[] { Target(Ore, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(OreChain(), plan);
            var manyTargets = Enumerable.Repeat(plan.Targets[0], PlanTreeBuilder.MaxRows + 1).ToArray();
            var exact = PlanTreeBuilder.Build(result, manyTargets.Take(PlanTreeBuilder.MaxRows).ToArray(), out var exactTruncated);
            Assert.AreEqual(PlanTreeBuilder.MaxRows, exact.Count);
            Assert.IsFalse(exactTruncated);
            var capped = PlanTreeBuilder.Build(result, manyTargets, out var cappedTruncated);
            Assert.AreEqual(PlanTreeBuilder.MaxRows, capped.Count);
            Assert.IsTrue(cappedTruncated);
        }

        [Test]
        public void 副産物だけで賄う目標から供給元と鉱石までたどる()
        {
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(Splitter(), plan), plan.Targets, out _);
            var branch = rows.SkipWhile(row => row.Depth != 0 || !row.Material.Equals(Slag)).ToArray();
            CollectionAssert.AreEqual(new[] { Slag, Dust, Ore }, branch.Select(row => row.Material));
            Assert.AreEqual(0d, branch[0].MachineCount);
            Assert.AreEqual(20d, branch[2].PerMinute, 1e-9);
        }

        [Test]
        public void 副産物と直接生産を併用するとき直属の原料は直接生産分だけを数える()
        {
            var plan = Plan(new[] { Target(Ingot, 30), Target(Slag, 20) }, Array.Empty<PlanStandardProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(WetSmeltWithSlag(), plan), plan.Targets, out _);
            var branch = rows.SkipWhile(row => row.Depth != 0 || !row.Material.Equals(Slag)).ToArray();
            var children = branch.Where(row => row.Depth == 1).ToArray();
            Assert.AreEqual(5d, children.Single(row => row.Material.Equals(Ore)).PerMinute, 1e-9);
            Assert.AreEqual(30d, children.Single(row => row.Material.Equals(Ingot)).PerMinute, 1e-9);
        }
    }
}
