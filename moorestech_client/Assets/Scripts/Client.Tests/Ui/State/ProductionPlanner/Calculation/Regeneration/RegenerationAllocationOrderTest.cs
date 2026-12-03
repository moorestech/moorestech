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
    public class RegenerationAllocationOrderTest
    {
        [TestCase(true, false, 1d, 9d, 9d, 0d)]
        [TestCase(true, true, 1d, 9d, 9d, 0d)]
        [TestCase(false, true, 10d, 0d, 0d, 9d)]
        public void 二つ目の入力が使用済み品か補助原料かは通常工程の発生元で決まる(bool fromZeolite, bool mineUnlocked,
            double expectedReturned, double expectedNew, double expectedSurplus, double expectedMined)
        {
            // ゼオライトを消費する酸素タンクか、石だけで作る空気タンクから同じウェハが1個出る
            // The same wafer comes from either a zeolite-consuming oxygen tank or an independent stone-fed air tank.
            var outputs = new List<MaterialAmount> { Amount(OxygenTank, 1), Amount(SpentZeolite, 10) };
            if (fromZeolite) outputs.Add(Amount(RejectedWafer, 1));
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 10) }, outputs.ToArray()),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1), Amount(RejectedWafer, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var goals = new List<PlanTarget> { Target(OxygenTank, 1) };
            if (!fromZeolite)
            {
                recipes.Add(BuildRecipe(DieRegenRecipe, Crusher, 10, new[] { Amount(Stone, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, 1) }));
                goals.Add(Target(AirTank, 1));
            }
            var sources = new List<ProductionSource> { new(Miner, Stone, 60) };
            if (mineUnlocked) sources.Add(new ProductionSource(Miner, RejectedWafer, 60));

            var result = ProductionPlanCalculator.Calculate(BuildCatalog(recipes, sources), Plan(goals, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var zeolite));
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            var returned = result.Processes.Single(row => row.IsRegeneration).ProducedPerMinute;
            Assert.AreEqual((expectedReturned, expectedNew, expectedSurplus, expectedMined),
                (returned, zeolite.ProducedPerMinute, spent.SurplusPerMinute, wafer.ProducedPerMinute));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 共有設備の代表素材に関係なく余った使用済み品を回収する(bool spentFirst)
        {
            var goals = new[] { Target(SpentZeolite, 1), Target(OxygenTank, 6) };
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(spentFirst ? goals : goals.Reverse().ToArray(), Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(11d, result.Processes.Where(r => r.IsRegeneration).Sum(r => r.ProducedPerMinute));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 他の目標のための併産で足りる素材は先頭でも再生しない(bool zeoliteFirst)
        {
            var recipes = new[]
            {
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1), Amount(AirTank, 1) }),
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 10) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var goals = new[] { Target(Zeolite, 6), Target(AirTank, 10), Target(OxygenTank, 1) };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(zeoliteFirst ? goals : goals.Reverse().ToArray(), Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsFalse(result.Processes.Any(row => row.IsRegeneration));
        }

        [Test]
        public void 同じ基底レシピの先頭の原料が余らなければ次のレベルを使う()
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 5, new[] { Amount(Zeolite, 1) }, new[] { Amount(RejectedWafer, 1) }),
                new ProductionRecipe(ZeoliteRegenRecipe, 1, Furnace, 1, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(Zeolite, 1) }),
                new ProductionRecipe(ZeoliteRegenRecipe, 2, Furnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));
            var run = result.Processes.Single(row => row.IsRegeneration);
            Assert.AreSame(recipes[4], ((RecipeProcess)run.Process).Recipe);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), run.Key);
        }

        [TestCase(1000, DemandSolveStatus.Converged, 2d)]
        [TestCase(255, DemandSolveStatus.Converged, 255d / 128d)]
        [TestCase(256, DemandSolveStatus.Converged, 2d)]
        public void 収支解と最終照合に基づいて再生の収束状態を返す(int spent, DemandSolveStatus status, double returned)
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, spent) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, NewFurnace, 5, new[] { Amount(Zeolite, 1) }, new[] { Amount(Coal, 2) }),
                BuildRecipe(DieRegenRecipe, Furnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 128), Amount(Coal, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(status, result.Status);
            Assert.AreEqual(returned, result.Processes.Single(row => row.IsRegeneration).ProducedPerMinute);
        }

        [Test]
        public void 使用しない採取候補があってもタンクから出た使用済み品を回収する()
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 2) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 2) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, SpentZeolite, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(12d, result.Processes.Where(r => r.IsRegeneration).Sum(r => r.ProducedPerMinute));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 共通の原料を取り合う再生だけは設備の優先度で選ぶ(bool zeoliteFirst)
        {
            var inputs = new[] { Amount(Zeolite, 1), Amount(Coal, 1) };
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, zeoliteFirst ? inputs : inputs.Reverse().ToArray(), new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, Furnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, Furnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, NewFurnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Coal, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(ProcessKey.Regeneration(Coal, WaferRegenRecipe), result.Processes.Single(r => r.IsRegeneration).Key);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 在庫上限に近い二工程の収支が独立した再生の有無によらず成立する(bool hasIndependentRun)
        {
            // ゼオライトの再生量に応じてシリコンの回収原料が生まれる。インゴットはその収支に依存しない
            // Zeolite regeneration drives spent silicon supply; ingot recycling is independent of both.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1), Amount(SpentZeolite, 100) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1), Amount(AirTank, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(DieRegenRecipe, NewFurnace, 5, new[] { Amount(PolySilicon, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Sand, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 5, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(SplitRecipe, NewFurnace, 5, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Coal, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 5, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1) }),
            };
            var goals = new[] { Target(OxygenTank, 1), Target(Zeolite, 9), Target(PolySilicon, 1), Target(Graphene, 1) };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Sand, 60), new ProductionSource(Miner, Coal, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(hasIndependentRun ? goals : goals.Take(3).ToArray(), Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(1001d / 101d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe))).ProducedPerMinute);
            Assert.AreEqual(1001d / 101d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(PolySilicon, WaferRegenRecipe))).ProducedPerMinute);
            if (hasIndependentRun)
            {
                Assert.AreEqual(1d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(Ingot, RegenRecipe))).ProducedPerMinute);
                Assert.AreEqual(0d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Standard(Ingot))).ProducedPerMinute);
            }
        }

        [Test]
        public void 通常と再生が同じ目標を作り切る交互の割当は半分ずつで収束する()
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(DieRegenRecipe, NewFurnace, 1, new[] { Amount(Zeolite, 1) }, new[] { Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1), Amount(OxygenTank, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 10) }, Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(5d, result.Processes.Single(r => r.IsRegeneration).ProducedPerMinute);
        }
    }
}
