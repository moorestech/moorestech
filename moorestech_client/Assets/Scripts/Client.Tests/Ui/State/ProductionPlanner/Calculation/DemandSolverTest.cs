using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class DemandSolverTest
    {
        [Test]
        public void 二百一工程の末端から採掘機まで需要が届く()
        {
            var materials = Enumerable.Range(0, 201).Select(_ => MaterialKey.Item(Guid.NewGuid())).Prepend(Ore).ToArray();
            var recipes = Enumerable.Range(0, 201).Select(index => BuildRecipe(Guid.NewGuid(), Crusher, 1d,
                new[] { Amount(materials[index], 1) }, new[] { Amount(materials[index + 1], 1) })).ToArray();
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60d) });
            var plan = Plan(new[] { Target(materials.Last(), 10d) }, Array.Empty<PlanStandardProcessSetting>());

            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(202d, result.Processes.Sum(process => process.MachineCountCeiling));
            Assert.IsTrue(result.TryGetProcess(Ore, out var ore));
            Assert.AreEqual(10d, ore.ProducedPerMinute);
        }

        [TestCase(true, 180d, 1d)]
        [TestCase(false, 57.14285715d, 2d)]
        public void 近似収束の両側で台数と電力を確定する(bool coproducts, double demand, double expectedMachines)
        {
            var firstInputs = coproducts ? Array.Empty<MaterialAmount>() : new[] { Amount(Slag, 1) };
            var secondInputs = coproducts ? Array.Empty<MaterialAmount>() : new[] { Amount(Dust, 1) };
            var firstOutputs = coproducts ? new[] { Amount(Dust, 2), Amount(Slag, 1) } : new[] { Amount(Dust, 2) };
            var secondOutputs = coproducts ? new[] { Amount(Slag, 2), Amount(Dust, 1) } : new[] { Amount(Slag, 1) };
            var seconds = coproducts ? 0.95d : 1d;
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, Crusher, seconds, firstInputs, firstOutputs),
                BuildRecipe(SmeltRecipe, Furnace, seconds, secondInputs, secondOutputs),
            }, Array.Empty<ProductionSource>());
            var plan = Plan(coproducts ? new[] { Target(Dust, demand), Target(Slag, demand) } : new[] { Target(Dust, demand) }, new[]
            {
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });

            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            foreach (var process in result.Processes) Assert.AreEqual(expectedMachines, process.MachineCountCeiling);
            Assert.AreEqual(expectedMachines * 70d, result.Power.ElectricWatts);
        }

        [Test]
        public void 相殺前の流量で検算して成立する循環を解く()
        {
            Assert.IsTrue(NonnegativeMaterialBalance.TrySolve(new[] { new[] { 2d, -1d }, new[] { -29d, 15d } },
                new[] { 10d, 0d }, out var rates));
            Assert.AreEqual(150d, rates[0].Runs, 1e-8);
            Assert.AreEqual(290d, rates[1].Runs, 1e-8);
        }

        [Test]
        public void 相殺で隠れる正の不足は未収束になる()
        {
            var net = new[] { new[] { 1e9, -1e9 }, new[] { -1e9, 1e9 }, new[] { 1d, 0d } };
            Assert.IsFalse(NonnegativeMaterialBalance.TrySolve(net, new[] { 0.00002d, 0d, 60d }, out _));
        }

        [Test]
        public void 複数出力の整数境界を元の素材収支で確かめる()
        {
            var net = new[] { new[] { 2d, 1d }, new[] { 3d, 5d } };
            Assert.IsTrue(NonnegativeMaterialBalance.TrySolve(net, new[] { 180d, 480d }, out var rates));
            Assert.AreEqual(70d, 40d * Math.Ceiling(rates[0].MachineCount(20d)) + 30d * Math.Ceiling(rates[1].MachineCount(20d)));
        }

        [TestCase(0.1d, 400d, 400d, 1d)]
        [TestCase(0.1d, 400d, 400.0000001d, 2d)]
        [TestCase(0.95d, 60d, 60d, 1d)]
        [TestCase(0.95d, 60d, 60.00000001d, 2d)]
        public void 相互群で他工程を賄う追加稼働が定格を跨げば設備と電力が増える(double seconds, double rated, double slagDemand, double expected)
        {
            var outputs = new[] { Amount(Dust, 1), Amount(Slag, 1) };
            var recipes = new[]
            {
                BuildRecipe(CrushRecipe, Crusher, seconds, new[] { Amount(Ore, 1) }, outputs),
                BuildRecipe(SmeltRecipe, Furnace, 1d, new[] { Amount(Ore, 1) }, outputs),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
            var plan = Plan(new[] { Target(Dust, rated), Target(Slag, slagDemand) }, new[]
            {
                new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
                new PlanStandardProcessSetting(Slag, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce),
            });
            var result = ProductionPlanCalculator.Calculate(catalog, plan);

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(slagDemand, dust.ProducedPerMinute);
            Assert.AreEqual(expected, dust.MachineCountCeiling);
            Assert.AreEqual(expected * 40d, dust.Power.ElectricWatts);
        }

        [Test]
        public void 鉱石チェーンは目標から毎分の需要を逆算する()
        {
            var solution = Solve(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(15d, solution.RunRate[Ingot], 1e-9, "精錬は毎分 15 回");
            Assert.AreEqual(7.5d, solution.RunRate[Dust], 1e-9, "粉砕は毎分 7.5 回");
            Assert.AreEqual(7.5d, solution.RunRate[Ore], 1e-9, "鉱石は毎分 7.5 個");
            Assert.AreEqual(new[] { Ingot, Dust, Ore }, solution.Materials);
        }

        [Test]
        public void 副産物は同素材の需要へ先に充当する()
        {
            // 目標は インゴット 30 と 鉱滓 20。精錬が 15 回で鉱滓 15 を出すので、鉱滓の工程は残り 5 だけ作る
            // Targets ingot 30 and slag 20; smelting 15 times yields 15 slag, so the slag process makes only the remaining 5
            var solution = Solve(WetSmeltWithSlag(), Plan(new[] { Target(Ingot, 30), Target(Slag, 20) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(15d, solution.ByproductCredit[Slag], 1e-9);
            Assert.AreEqual(5d, solution.RunRate[Slag], 1e-9);
            Assert.AreEqual(1500d, solution.RunRate[Water], 1e-9, "水は 15 回 × 100");
        }

        [Test]
        public void 往復する循環は収束する()
        {
            // TankCycle は全候補が循環するので自動は先頭を採る（ProcessResolver の警告が出る）。酸素だけなら往復で賄える
            // Every TankCycle candidate loops, so auto keeps the top one (ProcessResolver warns); oxygen alone is covered by the round trip
            var solution = Solve(TankCycle(), Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[FullTank], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(EmptyTank), "空タンクは副産物で足りる");
        }

        [Test]
        public void 同じレシピの2出力を目標にすると稼働量を共有して収束する()
        {
            // 粉 10・鉱滓 20 → 分離は 20 回。持ち主は先に見つかった粉で、鉱滓は副産物で賄い、粉は 10 余る
            // Dust 10 and slag 20 → 20 splits; dust (found first) owns the run, slag is covered as a by-product and dust has 10 spare
            var solution = Solve(Splitter(), Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(20d, solution.RunRate[Dust], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(Slag), "鉱滓の箱は機械を持たない（二重に数えない）");
            Assert.AreEqual(20d, solution.RunRate[Ore], 1e-9);
        }

        [Test]
        public void 再生レシピを自動で避けると収束し手動で選ぶと未収束になる()
        {
            var auto = Solve(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, auto.Status);
            Assert.AreEqual(5d, auto.RunRate[Ingot], 1e-9, "精錬 1 回 2 個");

            var regen = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.AreEqual(DemandSolveStatus.NotConverged, Solve(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, new[] { regen })).Status);
        }

        [Test]
        public void 部分解放の再生を自動で避けると収束する()
        {
            // 旧い判定（作り方の無い素材を得られると数える）では再生を採り、シリコン→ウェハ→失敗ウェハ→シリコンが回って未収束だった
            // The old check (counting no-way materials as obtainable) took regen and silicon → wafer → failed wafer → silicon never converged
            var solution = Solve(PartialRegen(), Plan(new[] { Target(Silicon, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[Silicon], 1e-9, "失敗ダイ 1 個→シリコン 1 個を毎分 10 回");
            Assert.AreEqual(10d, solution.RunRate[FailedDie], 1e-9);
        }

        [Test]
        public void 発散する循環は打ち切って未収束を返す()
        {
            var solution = Solve(DivergentCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.NotConverged, solution.Status);
            Assert.AreEqual(1000d, solution.RunRate[Ingot]);
            Assert.AreEqual(1000d, solution.RunRate[Dust]);
            Assert.AreEqual(1010d, solution.GrossDemand[Ingot]);
        }

        [Test]
        public void 供給にした素材はその先を展開しない()
        {
            var supply = new PlanStandardProcessSetting(Dust, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var solution = Solve(OreChain(), Plan(new[] { Target(Ingot, 30) }, new[] { supply }));
            Assert.AreEqual(15d, solution.RunRate[Dust], 1e-9, "供給は毎分量");
            Assert.IsFalse(solution.GrossDemand.ContainsKey(Ore));
        }

        private static DemandSolution Solve(Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            return DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan), RegenerationRuns.None.Flows);
        }
    }
}
