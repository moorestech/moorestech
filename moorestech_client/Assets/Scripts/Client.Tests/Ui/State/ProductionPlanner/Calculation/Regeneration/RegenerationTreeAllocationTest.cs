using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    public class RegenerationTreeAllocationTest
    {
        [TestCase(19.93355481727575d, 1)]
        [TestCase(19.933554817275753d, 2)]
        public void 再生の定格と直上で設備とツリーと電力の台数が一致する(double demand, int machines)
        {
            var plan = Plan(new[] { Target(OxygenTank, demand / 2) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), plan);
            var regen = result.Processes.Single(row => row.IsRegeneration);
            var branch = PlanTreeBuilder.Build(result, plan.Targets, out _).Single(row => row.Process.IsRegeneration);
            Assert.AreEqual(machines, regen.MachineCountCeiling);
            Assert.AreEqual(machines, ProcessMachineMath.Ceiling(branch.MachineCount));
            Assert.AreEqual(machines * 30d, regen.Power.ElectricWatts);
        }

        [TestCase(false, null)]
        [TestCase(true, null)]
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void 工程から戻る回収原料を再投入に含めず通常の供給元から全量を取得する(bool zeoliteMineUnlocked, bool? waferMineUnlocked)
        {
            // 酸素から使用済み品2個と、二原料の場合はウェハ1個が出る。どちらも再生は2個使い1個返す
            // Oxygen supplies two spent items and, for the second input, one wafer. Regeneration consumes two and returns one of each.
            var twoInputs = waferMineUnlocked.HasValue;
            var spentMaterials = twoInputs ? new[] { SpentZeolite, RejectedWafer } : new[] { SpentZeolite };
            var outputs = spentMaterials.Select(material => Amount(material, material.Equals(SpentZeolite) ? 2 : 1)).Prepend(Amount(OxygenTank, 1)).ToArray();
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, outputs),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, spentMaterials.Select(material => Amount(material, 2)).ToArray(),
                    spentMaterials.Select(material => Amount(material, 1)).Prepend(Amount(Zeolite, 1)).ToArray()),
            };
            var minedMaterials = new List<MaterialKey> { Stone };
            if (zeoliteMineUnlocked) minedMaterials.Add(SpentZeolite);
            if (waferMineUnlocked == true) minedMaterials.Add(RejectedWafer);
            var catalog = BuildCatalog(recipes, minedMaterials.Select(material => new ProductionSource(Miner, material, 60)).ToArray());
            var plan = Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var expected = twoInputs ? 0.5d : 1d;
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            var returned = result.Processes.Where(row => row.IsRegeneration).Sum(row => row.ProducedPerMinute);
            double waferSurplus = 0, waferProduced = 0;
            if (twoInputs)
            {
                Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
                waferSurplus = wafer.SurplusPerMinute;
                waferProduced = wafer.ProducedPerMinute;
            }
            var rows = PlanTreeBuilder.Build(result, plan.Targets, out _).ToList();
            var reused = rows.Where(row => row.IsRecycled).Sum(row => row.PerMinute);
            Assert.AreEqual((expected, 1d - expected, 2d - expected, twoInputs ? 0.5d : 0d, 0d, 0d, 0d),
                (returned, standard.ProducedPerMinute, spent.SurplusPerMinute, waferSurplus, spent.ProducedPerMinute, waferProduced, reused));

            // 再生枝の各原料が通常由来で全量流れ、再投入の札は出ない
            // Each spent input enters the regeneration branch in full from ordinary supply, without an internal-reuse row.
            var run = rows.Single(row => row.Process.IsRegeneration);
            var inputs = rows.Skip(rows.IndexOf(run) + 1).TakeWhile(row => run.Depth < row.Depth).Where(row => row.Depth == run.Depth + 1).ToArray();
            CollectionAssert.AreEquivalent(spentMaterials, inputs.Select(row => row.Material));
            Assert.IsTrue(inputs.All(row => row.PerMinute == 2d * expected));
            Assert.IsFalse(rows.Any(row => row.IsRecycled));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void 片方だけ戻る二つの回収原料は採取の解放にかかわらず全量を通常工程から取る(bool unlockSpent, bool unlockWafer)
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(RejectedWafer, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 3), Amount(RejectedWafer, 1) }, new[] { Amount(Zeolite, 1), Amount(SpentZeolite, 1) }),
            };
            var mined = new List<MaterialKey> { Stone };
            if (unlockSpent) mined.Add(SpentZeolite);
            if (unlockWafer) mined.Add(RejectedWafer);
            var catalog = BuildCatalog(recipes, mined.Select(material => new ProductionSource(Miner, material, 60)).ToArray());
            var plan = Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>());

            // 原料の採取と再投入はともにゼロ。併産された使用済み品1個が再生1/3回を賄う
            // No mining or internal reuse occurs: the one spent co-product covers a third of a craft.
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var recovered = result.Processes.Single(row => row.IsRegeneration).ProducedPerMinute;
            var reused = PlanTreeBuilder.Build(result, plan.Targets, out _).Where(row => row.IsRecycled).Sum(row => row.PerMinute);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual((DemandSolveStatus.Converged, 1d / 3d, 0d, 0d, 0d), (result.Status, recovered, reused, spent.ProducedPerMinute, wafer.ProducedPerMinute));
        }

        [Test]
        public void ウェハを石炭の回収原料に使う枝とゼオライトの補助原料に使う枝の由来を分ける()
        {
            var goals = new[] { Target(OxygenTank, 1), Target(AirTank, 1), Target(Graphene, 1) };
            var result = WithRegeneratedWafers(1, 1, 1, new[] { Amount(Ingot, 1), Amount(Coal, 1) }, goals);
            var rows = PlanTreeBuilder.Build(result, goals, out _).ToList();
            foreach (var material in new[] { Coal, Zeolite })
            {
                // それぞれの再生工程直下のウェハが引き当てた供給元を調べる
                // Inspect the supplier of the wafer consumed directly by each regeneration process.
                var waferSources = rows.Where(row => row.Process.IsRegeneration && row.Material.Equals(material) && !row.IsAncestorReference)
                    .SelectMany(run => rows.Skip(rows.IndexOf(run) + 1).TakeWhile(row => run.Depth < row.Depth)
                        .Where(row => row.Depth == run.Depth + 1 && row.Material.Equals(RejectedWafer)))
                    .SelectMany(wafer => rows.Skip(rows.IndexOf(wafer) + 1).TakeWhile(row => wafer.Depth < row.Depth)
                        .Where(row => row.Depth == wafer.Depth + 1)).ToList();
                if (material.Equals(Coal))
                {
                    Assert.IsFalse(waferSources.Any(row => row.Process.IsRegeneration));
                    Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(Coal, WaferRegenRecipe), out var run));
                    Assert.AreEqual(0d, run.Regeneration.RegeneratedInputOf(RejectedWafer).Runs);
                }
                else
                {
                    Assert.IsNotEmpty(waferSources);
                    Assert.IsTrue(waferSources.All(row => row.Process.IsRegeneration));
                }
            }
        }
    }
}
