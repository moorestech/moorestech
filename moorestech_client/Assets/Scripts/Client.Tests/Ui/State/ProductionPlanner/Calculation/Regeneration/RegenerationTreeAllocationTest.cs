using System;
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

        [Test]
        public void 工程から戻る回収原料を再投入に含めず通常の供給元から全量を取得する()
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 2) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 2) }, new[] { Amount(Zeolite, 1), Amount(SpentZeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var plan = Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(1d, spent.SurplusPerMinute);

            var rows = PlanTreeBuilder.Build(result, plan.Targets, out _).ToList();
            var run = rows.Single(row => row.Process.IsRegeneration);
            var branch = rows[rows.IndexOf(run) + 1];
            Assert.AreEqual(SpentZeolite, branch.Material);
            Assert.AreEqual(2d, branch.PerMinute);
            Assert.IsFalse(branch.IsRecycled);
            Assert.IsFalse(rows.Any(row => row.IsRecycled));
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
