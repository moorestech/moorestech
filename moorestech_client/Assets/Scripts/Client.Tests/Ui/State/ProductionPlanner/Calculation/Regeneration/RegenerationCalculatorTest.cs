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
    /// 計画内で出る使用済み品が再生工程に回り、不足分だけ通常の作り方で補うことを確かめる（ADR 0108 追補 2026-12-03）
    /// Verifies spent items made in the plan feed regeneration and only the shortfall uses the normal route (ADR 0108 addendum 2026-12-03)
    /// </summary>
    public class RegenerationCalculatorTest
    {
        [Test]
        public void 使用済みゼオライトは全量再生に回り新規は0になる()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regen = Single(result, Zeolite);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), regen.Key);
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9, "酸素 6 回 × 使用済み 2 個 = 12 個を 15 秒 5 個の再生で 2.4 回");
            Assert.AreEqual(2.4d * 301d / 1200d, regen.MachineCount, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.AreEqual(ZeoliteNewRecipe, ((RecipeProcess)standard.Process).Recipe.RecipeGuid, "新規の自動選定は従来どおり循環しない方");
            Assert.AreEqual(0d, standard.ProducedPerMinute, 1e-9);
            Assert.AreEqual(0d, standard.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(0d, spent.SurplusPerMinute, 1e-9, "使用済みは使い切る");
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2.4d, coal.ProducedPerMinute, 1e-9, "再生 1 回に石炭 1 個");

            // 再生工程は素材の通常工程の直後に並び、矢印は 入力→再生→素材
            // The regeneration process follows the standard one; arrows run inputs -> regeneration -> material
            var index = result.Processes.ToList().IndexOf(standard);
            Assert.AreSame(regen, result.Processes[index + 1]);
            var into = result.Edges.Single(e => e.Kind == PlanEdgeKind.Regeneration);
            Assert.AreEqual(regen.Key, into.FromProcess);
            Assert.AreEqual(ProcessKey.Standard(Zeolite), into.ToProcess);
            Assert.AreEqual(12d, into.PerMinute, 1e-9);
            Assert.AreEqual(12d, result.Edges.Single(e => e.ToProcess.Equals(regen.Key) && e.FromProcess.Equals(ProcessKey.Standard(SpentZeolite))).PerMinute, 1e-9);
        }

        [Test]
        public void 再生で足りない分だけ新規で作る()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6), Target(Zeolite, 3) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(12d, Single(result, Zeolite).ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.AreEqual(3d, standard.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(5.4d, coal.ProducedPerMinute, 1e-9, "新規 3 個＋再生 2.4 回");
        }

        [Test]
        public void 再生レシピが複数あれば候補順に割り当て需要を超えない()
        {
            var result = ProductionPlanCalculator.Calculate(SiliconLine(), Plan(new[] { Target(CutDie, 300) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regens = result.Processes.Where(p => p.IsRegeneration).ToList();
            CollectionAssert.AreEqual(new[] { ProcessKey.Regeneration(PolySilicon, WaferRegenRecipe), ProcessKey.Regeneration(PolySilicon, DieRegenRecipe) }, regens.Select(p => p.Key).ToArray(), "ウェハの再生（候補の先頭）から割り当てる");
            Assert.AreEqual(8d, regens[0].ProducedPerMinute, 1e-9, "失敗ウェハ 1 枚 → 8 個");
            Assert.AreEqual(2d, regens[1].ProducedPerMinute, 1e-9, "シリコンの需要 10 の残り 2 だけ");
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var standard));
            Assert.AreEqual(0d, standard.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(RejectedDie, out var dies));
            Assert.AreEqual(180d, dies.SurplusPerMinute, 1e-9, "300 個のうち再生 2 回 × 60 個だけ使い、残りは余剰");
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafers));
            Assert.AreEqual(0d, wafers.SurplusPerMinute, 1e-9);
            Assert.AreEqual(ProcessKey.Standard(ExposedChip), wafers.ModuleOwner, "再生が失敗ウェハを要求しても、露光の設備は主産物が担当する");
        }

        [Test]
        public void シリコンも目標にすると再生と新規が両方動く()
        {
            var result = ProductionPlanCalculator.Calculate(SiliconLine(), Plan(new[] { Target(CutDie, 300), Target(PolySilicon, 30) }, Array.Empty<PlanProcessSetting>()));

            var regens = result.Processes.Where(p => p.IsRegeneration).ToList();
            Assert.AreEqual(8d, regens[0].ProducedPerMinute, 1e-9);
            Assert.AreEqual(5d, regens[1].ProducedPerMinute, 1e-9, "失敗ダイ 300 個 ÷ 60 = 5 回");
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var standard));
            Assert.AreEqual(27d, standard.ProducedPerMinute, 1e-9, "需要 40 − 再生 13");
            Assert.IsTrue(result.TryGetProcess(Sand, out var sand));
            Assert.AreEqual(54d, sand.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(RejectedDie, out var dies));
            Assert.AreEqual(0d, dies.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 使用済み品1つに再生レシピが2つあっても再生工程は1つ()
        {
            // ADR 追補: 1 つの使用済み品に再生レシピが複数（石炭版／木炭版）なら、自動選定の規則で 1 つ
            // ADR addendum: when one spent item has several recycling recipes (coal / charcoal), the auto-selection rule picks one
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWithCharcoal(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            var regen = Single(result, Zeolite);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), regen.Key, "候補の先頭の石炭版");
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.IsFalse(result.Processes.Any(p => p.Key.Equals(ProcessKey.Regeneration(Zeolite, ZeoliteCharcoalRegenRecipe))), "木炭版は並ばない");
        }

        private static ProcessResult Single(ProductionPlanResult result, MaterialKey material) => result.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(material));
    }
}
