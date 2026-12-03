using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    public class RegenerationInteractionTest
    {
        [Test]
        public void 他の再生工程が消費する石炭も使用済み品から戻す()
        {
            // タンク用とゼオライト再生用に石炭が1個ずつ必要。タンクの副産物から2個とも戻せる
            // The tank and zeolite regeneration each need one coal; the tank's by-products can regenerate both.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1), Amount(AirTank, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(DieRegenRecipe, Crusher, 5, new[] { Amount(Coal, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, 2) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(Coal, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(Coal, 1) }),
            };
            var result = Calculate(recipes);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Coal, WaferRegenRecipe), out var regen));
            Assert.AreEqual(2d, regen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2d, coal.DemandPerMinute);
            Assert.AreEqual(0d, coal.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var spent));
            Assert.AreEqual(0d, spent.SurplusPerMinute);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void 同じ二素材を返す再生は副産物だけで足りる素材に重ねない(int siliconDemand)
        {
            // どちらの使用済み品からも両素材を1個ずつ戻せる。需要が違う場合は小さい方を副産物で全量賄う
            // Either spent item returns one of each material; co-products cover the smaller demand when the requirements differ.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1), Amount(PolySilicon, siliconDemand) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(RejectedWafer, siliconDemand) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1), Amount(PolySilicon, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 1), Amount(Zeolite, 1) }),
            };
            var result = Calculate(recipes);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var runs = result.Processes.Where(p => p.IsRegeneration).ToList();
            var owner = siliconDemand == 1 ? Zeolite : PolySilicon;
            Assert.IsTrue(runs.All(run => run.Key.Material.Equals(owner)), "副産物で足りる素材には再生工程を付けない");
            Assert.AreEqual(siliconDemand, runs.Sum(run => run.ProducedPerMinute));
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var zeolite));
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var silicon));
            Assert.AreEqual(0d, zeolite.ProducedPerMinute);
            Assert.AreEqual(0d, silicon.ProducedPerMinute);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 同じ副産物を補助原料と回収原料へ二重に回さない(bool coalFirst)
        {
            var result = CalculateSharedWafer(coalFirst, 1, 1, false);

            // 先の素材だけが再生し、もう片方は新規で賄う。使用済み品を得るために目標を増産しない
            // Only the first material regenerates; the other uses its standard route. The targets never overproduce to generate spent inputs.
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var expected = coalFirst ? ProcessKey.Regeneration(Coal, WaferRegenRecipe) : ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
            Assert.AreEqual(expected, result.Processes.Single(p => p.IsRegeneration).Key);
            Assert.IsTrue(result.TryGetProcess(coalFirst ? Zeolite : Coal, out var standard));
            Assert.AreEqual(1d, standard.ProducedPerMinute);
            foreach (var target in new[] { OxygenTank, AirTank })
            {
                Assert.IsTrue(result.TryGetProcess(target, out var process));
                Assert.AreEqual(1d, process.ProducedPerMinute);
                Assert.AreEqual(0d, process.SurplusPerMinute);
            }
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(1d, wafer.DemandPerMinute);
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void 共有する補助原料が一部しか余らなければその分だけ再生する(bool coalFirst, int wafersPerTank)
        {
            // ゼオライト再生1回にウェハ2枚。先の工程に割り当てた後の残り1枚で0.5回だけ加工できる
            // Zeolite regeneration needs two wafers per craft. The one wafer still available supplies half a craft.
            var result = CalculateSharedWafer(coalFirst, wafersPerTank, 2, false);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var regen));
            Assert.AreEqual(0.5d, regen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(AirTank, out var tank));
            Assert.AreEqual(1d, tank.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(wafersPerTank, wafer.DemandPerMinute);
        }

        [Test]
        public void 別の採取元を選べる補助原料なら余りを超えた分を採取する()
        {
            var result = CalculateSharedWafer(false, 1, 2, true);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var regen));
            Assert.AreEqual(1d, regen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(1d, wafer.ProducedPerMinute);
            Assert.AreEqual(2d, wafer.DemandPerMinute);
        }

        [Test]
        public void 別の再生が返した副産物も補助原料として使える()
        {
            // 空気タンクからウェハ1枚、インゴットの再生からもう1枚をもらってゼオライトを1回再生する
            // One wafer from the air tank and one from ingot regeneration together fuel one zeolite craft.
            var recipes = SharedWaferRecipes(1, 2).Concat(new[]
            {
                BuildRecipe(SplitRecipe, Crusher, 10, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 40, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1), Amount(RejectedWafer, 1) }),
            }).ToArray();
            var targets = new[] { Target(OxygenTank, 1), Target(AirTank, 1), Target(Graphene, 1) };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var regen));
            Assert.AreEqual(1d, regen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(2d, wafer.DemandPerMinute);
            Assert.AreEqual(0d, wafer.SurplusPerMinute);
        }

        private static ProductionPlanResult CalculateSharedWafer(bool coalFirst, int wafersPerTank, int wafersPerCraft, bool mineableWafer)
        {
            var recipes = SharedWaferRecipes(wafersPerTank, wafersPerCraft);
            var targets = coalFirst ? new[] { Target(AirTank, 1), Target(OxygenTank, 1) } : new[] { Target(OxygenTank, 1), Target(AirTank, 1) };
            var stone = new ProductionSource(Miner, Stone, 60);
            var sources = mineableWafer ? new[] { stone, new ProductionSource(NewFurnace, RejectedWafer, 60) } : new[] { stone };
            var catalog = BuildCatalog(recipes, sources);
            return ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanProcessSetting>()));
        }

        private static ProductionRecipe[] SharedWaferRecipes(int wafersPerTank, int wafersPerCraft)
        {
            // 空気タンクの副産物のウェハはゼオライト再生の補助原料にも石炭再生の回収原料にもなる
            // The air tank’s by-product wafer can fuel zeolite regeneration or supply coal regeneration.
            return new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(DieRegenRecipe, Crusher, 5, new[] { Amount(Coal, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, wafersPerTank) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(RejectedWafer, wafersPerCraft) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(Coal, 1) }),
            };
        }

        private static ProductionPlanResult Calculate(ProductionRecipe[] recipes)
        {
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            return ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanProcessSetting>()));
        }
    }
}
