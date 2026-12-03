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
    public class RegenerationSharedInputTest
    {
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
            var targets = new[] { Target(OxygenTank, 1), Target(AirTank, 1), Target(Graphene, 1) };
            var result = WithRegeneratedWafers(1, 1, 2, new[] { Amount(Ingot, 1) }, targets);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var regen));
            Assert.AreEqual(1d, regen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(2d, wafer.DemandPerMinute);
            Assert.AreEqual(0d, wafer.SurplusPerMinute);
        }

        [TestCase(false, 1, 1, 1, 1d, 1d)]
        [TestCase(true, 1, 1, 1, 1d, 1d)]
        [TestCase(false, 2, 1, 2, 1d, 1d)]
        [TestCase(true, 2, 1, 2, 2d, 0.5d)]
        [TestCase(false, 1, 2, 1, 1d, 1d)]
        public void 補助原料には再生由来を先に使い通常由来を回収に残す(bool coalFirst, int ordinary, int regenerated, int fuelPerCraft, double coalRecovery, double zeoliteRecovery)
        {
            var targets = coalFirst ? new[] { Target(AirTank, 1), Target(OxygenTank, 1), Target(Graphene, 1) }
                : new[] { Target(OxygenTank, 1), Target(AirTank, 1), Target(Graphene, 1) };
            var result = WithRegeneratedWafers(ordinary, regenerated, fuelPerCraft, new[] { Amount(Ingot, 1), Amount(Coal, 1) }, targets);

            // 通常のウェハだけが石炭の回収に使える。燃料への残りと回収量から余剰も確かめる
            // Only ordinary wafers can regenerate coal. Check both consumers and the wafers left over.
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Coal, WaferRegenRecipe), out var coalRegen));
            Assert.AreEqual(coalRecovery, coalRegen.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2d - coalRecovery, coal.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var zeolite));
            Assert.AreEqual(zeoliteRecovery, zeolite.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            var used = zeoliteRecovery * fuelPerCraft + coalRecovery;
            Assert.AreEqual(used, wafer.DemandPerMinute);
            Assert.AreEqual(ordinary + regenerated - used, wafer.SurplusPerMinute);
        }

        [Test]
        public void 再投入で戻る補助原料は純消費だけで再生回数を制限する()
        {
            // 石炭は通常工程から毎分1を受け取り、再生は毎回2を投入して1を戻す
            // Standard equipment yields one coal per minute; each regeneration craft consumes two and returns one.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 10), Amount(Coal, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(Coal, 2) },
                    new[] { Amount(Zeolite, 1), Amount(Coal, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1), Target(Zeolite, 9) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regeneration = result.Processes.Single(process => process.IsRegeneration);
            Assert.AreEqual(1d, regeneration.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.AreEqual(9d, standard.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2d, coal.DemandPerMinute);
            Assert.AreEqual(0d, coal.SurplusPerMinute);
            var returns = result.Edges.Single(edge => edge.FromProcess.Equals(regeneration.Key) && edge.ToProcess.Material.Equals(Coal));
            Assert.AreEqual(1d, returns.PerMinute);
        }

        [Test]
        public void 後の工程が全量を再投入する補助原料は前の工程に渡さない()
        {
            // タンクから得る石炭1個でゼオライトを0.5回再生し、シリコンは自身の戻りだけで再生する
            // One coal from the tank supports half a zeolite craft; silicon regeneration reuses all its own coal.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1), Amount(PolySilicon, 1) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(RejectedWafer, 1), Amount(Coal, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(Coal, 2) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1), Amount(Coal, 1) }, new[] { Amount(PolySilicon, 1), Amount(Coal, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(OxygenTank, out var tank));
            Assert.AreEqual(1d, tank.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), out var zeolite));
            Assert.AreEqual(0.5d, zeolite.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(PolySilicon, WaferRegenRecipe), out var silicon));
            Assert.AreEqual(1d, silicon.ProducedPerMinute);
        }

        private static ProductionPlanResult WithRegeneratedWafers(int ordinary, int regenerated, int fuelPerCraft, MaterialAmount[] grapheneInputs, PlanTarget[] targets)
        {
            var recipes = SharedWaferRecipes(ordinary, fuelPerCraft).Concat(new[]
            {
                BuildRecipe(SplitRecipe, Crusher, 10, grapheneInputs, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 40, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1), Amount(RejectedWafer, regenerated) }),
            }).ToArray();
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            return ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanStandardProcessSetting>()));
        }

        private static ProductionPlanResult CalculateSharedWafer(bool coalFirst, int wafersPerTank, int wafersPerCraft, bool mineableWafer)
        {
            var recipes = SharedWaferRecipes(wafersPerTank, wafersPerCraft);
            var targets = coalFirst ? new[] { Target(AirTank, 1), Target(OxygenTank, 1) } : new[] { Target(OxygenTank, 1), Target(AirTank, 1) };
            var stone = new ProductionSource(Miner, Stone, 60);
            var sources = mineableWafer ? new[] { stone, new ProductionSource(NewFurnace, RejectedWafer, 60) } : new[] { stone };
            var catalog = BuildCatalog(recipes, sources);
            return ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanStandardProcessSetting>()));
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

    }
}
