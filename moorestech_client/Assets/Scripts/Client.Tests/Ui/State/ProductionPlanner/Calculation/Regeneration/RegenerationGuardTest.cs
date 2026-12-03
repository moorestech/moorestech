using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 手動の作り方・供給・循環レシピの代用では再生工程を足さず、使用済み品の無い計画は変わらないことを確かめる
    /// Verifies no regeneration is added for a manual route, supply or a looping fallback, and plans without spent items are unchanged
    /// </summary>
    public class RegenerationGuardTest
    {
        [Test]
        public void 素材を計算しないにすると再生せず使用済みは余剰になる()
        {
            var supply = new PlanProcessSetting(Zeolite, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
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
            var manual = new PlanProcessSetting(Zeolite, new ManualRecipeChoice(ZeoliteNewRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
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
            var manual = new PlanProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, new[] { manual }));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
        }

        [Test]
        public void 燃料に作り方が無くても使用済み品は再生に回る()
        {
            // 石炭の採掘元を抜く。石炭は得られないが素材へ戻らないので使用済み品に数えず、未解放の箱で止まる
            // Drop the coal source; coal is unobtainable but does not lead back to zeolite, so it is not a spent item and stops at a locked box
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWithoutCoalSource(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            var regen = result.Processes.Single(p => p.IsRegeneration);
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2.4d, coal.DemandPerMinute, 1e-9, "石炭の需要は普通の需要として出る");
        }

        [Test]
        public void 循環レシピで代用している素材には再生を足さない()
        {
            var result = ProductionPlanCalculator.Calculate(TankCycle(), Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>()));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration && p.Process is RecipeProcess { IsAutoCycleFallback: true }));
            foreach (var process in result.Processes.Where(p => p.IsRegeneration))
            {
                Assert.IsTrue(result.TryGetProcess(process.Key.Material, out var standard));
                Assert.IsFalse(standard.IsAutoCycleFallback, $"{process.Key} は循環レシピで代用している素材に足された");
            }
        }

        [Test]
        public void グラフェンの使用済みインゴットは全量再生に回る()
        {
            // 既存の RegenCycle（v8 の銅板と同じ形）。インゴットは新規 0、再生 30
            // Existing RegenCycle (same shape as v8 copper plate): ingot new 0, regen 30
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, Array.Empty<PlanProcessSetting>()));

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
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>()));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(10d, ingot.ProducedPerMinute, 1e-9);
        }
    }
}
