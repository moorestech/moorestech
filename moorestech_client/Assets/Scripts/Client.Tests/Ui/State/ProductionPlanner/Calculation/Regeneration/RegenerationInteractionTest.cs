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
    public class RegenerationInteractionTest
    {
        [Test]
        public void 二つの再生が互いの原料を補う収支を解く()
        {
            // 各再生が相手の主産物を9個使う。毎分1回ずつで目標分も満たす
            // Each regeneration uses nine units of the other's output; one craft per minute also covers the targets.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 10) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 10, new[] { Amount(PolySilicon, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, 10) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(PolySilicon, 9) }, new[] { Amount(Zeolite, 10) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1), Amount(Zeolite, 9) }, new[] { Amount(PolySilicon, 10) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Zeolite, 60), new ProductionSource(Miner, PolySilicon, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1), Target(AirTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.AreEqual(new[] { 10d, 10d }, result.Processes.Where(process => process.IsRegeneration).Select(process => process.ProducedPerMinute).ToArray());
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var zeolite));
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var silicon));
            Assert.AreEqual((0d, 0d), (zeolite.ProducedPerMinute, silicon.ProducedPerMinute));
        }

        [Test]
        public void 通常の製法も回収原料を出す場合に台数と電力が収束する()
        {
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 119.95d, new[] { Amount(SpentZeolite, 3) }, new[] { Amount(Zeolite, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var run = result.Processes.Single(process => process.IsRegeneration);
            Assert.AreEqual((0.5d, 1d, 30d), (run.ProducedPerMinute, run.MachineCountCeiling, run.Power.ElectricWatts));
        }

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

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void 他素材の再生で出た副産物は手動の製法や採取を減らさない(bool useSource, bool isAuxiliary)
        {
            // 補助原料として使う場合も、手動指定の素材は戻りを差し引かず全量を調達する
            // A manually sourced auxiliary still requires full procurement even when regeneration returns part of it.
            var targetInputs = isAuxiliary ? new[] { Amount(Zeolite, 1) } : new[] { Amount(Zeolite, 1), Amount(PolySilicon, 2) };
            var regenerationInputs = isAuxiliary ? new[] { Amount(SpentZeolite, 1), Amount(PolySilicon, 2) } : new[] { Amount(SpentZeolite, 1) };
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, targetInputs,
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, regenerationInputs, new[] { Amount(Zeolite, 1), Amount(PolySilicon, isAuxiliary ? 1 : 2) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, PolySilicon, 60) });
            PlanMachineChoice choice = useSource ? new ManualSourceChoice(Miner.BlockGuid) : new ManualRecipeChoice(SiliconNewRecipe);
            var manual = new PlanStandardProcessSetting(PolySilicon, choice, Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var targets = new[] { Target(OxygenTank, 1) };
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(targets, new[] { manual }));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regeneration = result.Processes.Single(process => process.IsRegeneration);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), regeneration.Key);
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var silicon));
            Assert.AreEqual(2d, silicon.ProducedPerMinute);
            Assert.AreEqual(2d, silicon.DemandPerMinute);
            Assert.AreEqual(isAuxiliary ? 1d : 2d, silicon.SurplusPerMinute);
            var byproduct = result.Edges.Single(edge => edge.FromProcess.Equals(regeneration.Key) && edge.ToProcess.Material.Equals(PolySilicon));
            Assert.AreEqual((PlanEdgeKind.Byproduct, isAuxiliary ? 1d : 2d), (byproduct.Kind, byproduct.PerMinute));
            var siliconRow = PlanTreeBuilder.Build(result, targets, out _).Single(row => row.Material.Equals(PolySilicon));
            Assert.IsFalse(siliconRow.IsRecycled);
            Assert.AreEqual(2d, siliconRow.PerMinute);
        }

        [Test]
        public void 再生の余剰しかない素材では相互に併産する通常レシピを起動しない()
        {
            // 石炭とシリコンは相互に併産する。再生が使う石炭だけを通常工程で作る
            // Coal and silicon co-produce each other; only coal is needed for regeneration.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1), Amount(PolySilicon, 1) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(Coal, 1) },
                    new[] { Amount(Zeolite, 1), Amount(PolySilicon, 1) }),
                BuildRecipe(DieRegenRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 2), Amount(PolySilicon, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 3) }, new[] { Amount(PolySilicon, 2), Amount(Coal, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 10) }, Array.Empty<PlanStandardProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(10d, coal.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var silicon));
            Assert.AreEqual(0d, silicon.ProducedPerMinute);
            Assert.IsTrue(result.TryGetProcess(Stone, out var stone));
            Assert.AreEqual(5d, stone.ProducedPerMinute);
        }

        private static ProductionPlanResult Calculate(ProductionRecipe[] recipes)
        {
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            return ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(OxygenTank, 1) }, Array.Empty<PlanStandardProcessSetting>()));
        }
    }
}
