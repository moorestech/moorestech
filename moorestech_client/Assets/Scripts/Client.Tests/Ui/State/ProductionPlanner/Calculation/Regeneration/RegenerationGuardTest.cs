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
    public class RegenerationGuardTest
    {
        [Test]
        public void 再生が上限まで交互に切り替わっても独立した再生を残す()
        {
            // 酸素を併産する再生は次の回に自身の回収原料を失う。インゴットへの回収原料は毎回出る
            // The oxygen-producing route loses its own spent input on the next round. The ingot route keeps its spent supply.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(DieRegenRecipe, NewFurnace, 5, new[] { Amount(Zeolite, 1) }, new[] { Amount(AirTank, 1), Amount(BlankWafer, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                new ProductionRecipe(ZeoliteRegenRecipe, 1, Furnace, 1, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1), Amount(OxygenTank, 1) }),
                new ProductionRecipe(ZeoliteRegenRecipe, 2, Furnace, 5, new[] { Amount(BlankWafer, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SplitRecipe, NewFurnace, 5, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Coal, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 5, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1) }),
            };
            var goals = new[] { Target(OxygenTank, 10), Target(Zeolite, 10), Target(AirTank, 1), Target(Graphene, 1) };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(goals, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.RegenerationRoundLimitReached, result.Status);
            Assert.AreEqual(1d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Regeneration(Ingot, RegenRecipe))).ProducedPerMinute);
            Assert.AreEqual(0d, result.Processes.Single(row => row.Key.Equals(ProcessKey.Standard(Ingot))).ProducedPerMinute);
        }

        [Test]
        public void 素材を計算しないにすると再生せず使用済みは余剰になる()
        {
            var supply = new PlanStandardProcessSetting(Zeolite, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, new[] { supply }));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(12d, spent.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 作り方を手で選んだ素材は再生せず選んだ作り方で全量を作る()
        {
            // 裁定 2026-12-04「手動なら再生しない」。使用済みゼオライトは余剰に出る
            // Ruling 2026-12-04 "no regeneration when manual"; spent zeolite shows as surplus
            var manual = new PlanStandardProcessSetting(Zeolite, new ManualRecipeChoice(ZeoliteNewRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, new[] { manual }));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var zeolite));
            Assert.AreEqual(12d, zeolite.ProducedPerMinute, 1e-9, "選んだ新規レシピで全量");
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(12d, spent.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 手動で再生レシピを選んだ素材にも再生工程を重ねない()
        {
            // 手動の素材は再生しない規則が先に効く（収束するかは形次第なので問わない）
            // The no-regeneration-when-manual rule applies first (convergence depends on the shape, so not asserted)
            var manual = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, new[] { manual }));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
        }

        [Test]
        public void 燃料に作り方が無くても使用済み品は再生に回る()
        {
            // 石炭の採掘元を抜く。石炭は得られないが素材へ戻らないので使用済み品に数えず、未解放の箱で止まる
            // Drop the coal source; coal is unobtainable but does not lead back to zeolite, so it is not a spent item and stops at a locked box
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWithoutCoalSource(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanStandardProcessSetting>()));

            var regen = result.Processes.Single(p => p.IsRegeneration);
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2.4d, coal.DemandPerMinute, 1e-9, "石炭の需要は普通の需要として出る");
        }

        [Test]
        public void 循環レシピで代用している素材には再生を足さない()
        {
            // 自己投入で純増する先順位と、そこで出る使用済み品を戻す後順位はどちらも循環
            // Both candidates cycle: the first recipe is net positive with self-feed, and the second consumes its spent by-product.
            var recipes = new[]
            {
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Zeolite, 1) }, new[] { Amount(Zeolite, 2), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, Array.Empty<ProductionSource>());
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Zeolite, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.IsTrue(standard.IsAutoCycleFallback);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(1d, spent.SurplusPerMinute);
            Assert.IsFalse(result.Processes.Any(process => process.IsRegeneration && process.Key.Material.Equals(Zeolite)));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        public void 消費ゼロの枠は再生の回収原料にも補助原料にもならない(int spentPerRun, int expectedRecovery)
        {
            // 通常工程に余剰が出る素材でも、消費ゼロなら依存関係と必要量から外す
            // Zero-consumption inputs add no dependencies or demand, even when ordinary equipment produces them as surplus.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(Coal, 1), Amount(Water, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, spentPerRun), Amount(Coal, 0), Amount(Water, 0) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60), new ProductionSource(Pump, Water, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(expectedRecovery, result.Processes.Where(process => process.IsRegeneration).Sum(process => process.ProducedPerMinute));
            foreach (var material in new[] { Coal, Water })
            {
                Assert.IsTrue(result.TryGetProcess(material, out var fuel));
                Assert.AreEqual(0d, fuel.DemandPerMinute);
                Assert.AreEqual(1d, fuel.SurplusPerMinute);
            }
        }

        [Test]
        public void グラフェンの使用済みインゴットは全量再生に回る()
        {
            // 既存の RegenCycle（v8 の銅板と同じ形）。インゴットは新規 0、再生 30
            // Existing RegenCycle (same shape as v8 copper plate): ingot new 0, regen 30
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regen = result.Processes.Single(p => p.IsRegeneration);
            Assert.AreEqual(ProcessKey.Regeneration(Ingot, RegenRecipe), regen.Key);
            Assert.AreEqual(30d, regen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(0d, ingot.ProducedPerMinute, 1e-9);
            Assert.IsFalse(result.Processes.Any(p => p.Key.Material.Equals(Ore) && 0d < p.ProducedPerMinute), "新規の精錬が動かないので鉱石は掘らない（箱自体が無くてよい）");
        }

        [Test]
        public void 使用済み品の出ない計画は再生工程を持たない()
        {
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(10d, ingot.ProducedPerMinute, 1e-9);
        }
    }
}
