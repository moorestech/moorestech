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
    public class RegenerationAllocationOrderTest
    {
        [TestCase(true)]
        [TestCase(false)]
        public void 共有設備の代表素材に関係なく余った使用済み品を回収する(bool spentFirst)
        {
            var goals = new[] { Target(SpentZeolite, 1), Target(OxygenTank, 6) };
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(spentFirst ? goals : goals.Reverse().ToArray(), Array.Empty<PlanStandardProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(11d, result.Processes.Where(r => r.IsRegeneration).Sum(r => r.ProducedPerMinute));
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
