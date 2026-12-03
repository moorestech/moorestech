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
    public class RegenerationCoproductTest
    {
        [Test]
        public void 通常工程と別の再生工程の副産物で足りる素材は再生しない()
        {
            // 目標はシリコン3個を使う。空気タンクを作ると1個、ゼオライトを再生すると2個が副産物になる
            // The target consumes three silicon. Making its air tank yields one, and regenerating its zeolite yields two.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1), Amount(PolySilicon, 3), Amount(AirTank, 1) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(RejectedWafer, 3) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b110"), Furnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(AirTank, 1), Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 8, new[] { Amount(Sand, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1) }, new[] { Amount(Zeolite, 1), Amount(PolySilicon, 2) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Sand, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            // 失敗ウェハは使わずに残し、ゼオライトだけを再生する
            // Leave all rejected wafers unused and regenerate only zeolite.
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            CollectionAssert.AreEqual(new[] { ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe) }, result.Processes.Where(p => p.IsRegeneration).Select(p => p.Key));
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var silicon));
            Assert.AreEqual(0d, silicon.ProducedPerMinute);
            Assert.AreEqual(0d, silicon.SurplusPerMinute);
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafer));
            Assert.AreEqual(3d, wafer.SurplusPerMinute);
        }
    }
}
