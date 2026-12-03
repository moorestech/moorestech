using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 再生工程のモジュールが台数と戻す量に効き、通常工程のモジュールとは別に持つことを確かめる（裁定 2026-12-04）
    /// Verifies regeneration modules change machine count and returned amount, kept apart from the standard process's modules (ruling 2026-12-04)
    /// </summary>
    public class RegenerationModuleTest
    {
        private static readonly RegenerationProcessKey RegenKey = ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
        private ProductionModule _speed;
        private ProductionModule _productivity;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _productivity = ModuleNamed("TestProductivityModule");

            #region Internal

            ProductionModule ModuleNamed(string name)
            {
                var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
                return new ProductionModule(MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master, 1);
            }

            #endregion
        }

        [Test]
        public void 再生の速度モジュールは台数だけを減らす()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _speed }), PlanWith(new[] { Target(OxygenTank, 6) }, new[] { new PlanRegenerationSetting(RegenKey, new[] { _speed.ItemGuid }) }));

            // 15 秒 × 1/1.5 = 200 ティック＋開始の 1。回数は 2.4 のまま
            // 15 s × 1/1.5 = 200 ticks plus the start tick; still 2.4 crafts
            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(2.4d * 201d / 1200d, regen.MachineCount, 1e-9);
            Assert.AreEqual(RegenKey, regen.ModuleOwner, "再生のモジュールは再生工程が持つ");
        }

        [Test]
        public void 再生の生産性モジュールは1回の戻し量を増やし回数と使用済み品の消費を減らす()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _productivity }), PlanWith(new[] { Target(OxygenTank, 6) }, new[] { new PlanRegenerationSetting(RegenKey, new[] { _productivity.ItemGuid }) }));

            // 1 回で 10 個戻るので需要 12 に 1.2 回。使用済みは 6 個だけ使い、残り 6 個は余剰。石炭は 1.2
            // 10 per craft, so 1.2 crafts cover 12; only 6 spent are used and 6 are surplus; coal is 1.2
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(1.2d * 451d / 1200d, regen.MachineCount, 1e-9, "処理時間 1.5 倍: 300 × 1.5＋1 ティック");
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(6d, spent.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(1.2d, coal.ProducedPerMinute, 1e-9);
        }

        [Test]
        public void 再生のモジュールだけを替えても画面の工場は計算し直す()
        {
            // 同じ工場で、設定件数を固定して装着内容と工程キーを一つずつ変える
            // Reuse one factory and change the module and its process key separately, keeping the setting count fixed.
            var otherRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b301");
            var otherKey = ProcessKey.Regeneration(PolySilicon, otherRecipe);
            var catalog = BuildTwoLines(otherRecipe);
            var factory = new Client.Ui.State.ProductionPlanner.ViewModel.ProductionPlannerViewModelFactory();
            var session = new Client.Ui.State.ProductionPlanner.ProductionPlannerSession();
            var targets = new[] { Target(OxygenTank, 6), Target(BlankWafer, 6) };

            var speed = ResultWith(RegenKey, _speed.ItemGuid);
            var productivity = ResultWith(RegenKey, _productivity.ItemGuid);
            var moved = ResultWith(otherKey, _productivity.ItemGuid);
            AssertZeolite(speed, 2.4d * 201d / 1200d, 0d);
            AssertZeolite(productivity, 1.2d * 451d / 1200d, 6d);
            AssertZeolite(moved, 2.4d * 301d / 1200d, 0d);
            Assert.IsTrue(moved.TryGetProcess(otherKey, out var other));
            Assert.AreEqual(1.2d * 451d / 1200d, other.MachineCount, 1e-9);

            #region Internal

            ProductionPlanResult ResultWith(RegenerationProcessKey key, Guid module)
            {
                var plan = PlanWith(targets, new[] { new PlanRegenerationSetting(key, new[] { module }) });
                return ((Client.Ui.State.ProductionPlanner.ViewModel.PlanContext)factory.Build(new[] { plan }, catalog, session).Plan).Result;
            }

            static void AssertZeolite(ProductionPlanResult result, double machineCount, double spentSurplus)
            {
                Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
                Assert.AreEqual(machineCount, regen.MachineCount, 1e-9);
                Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
                Assert.AreEqual(spentSurplus, spent.SurplusPerMinute, 1e-9);
            }

            ProductionCatalog BuildTwoLines(Guid regenerationRecipe)
            {
                // 独立した再生工程を追加し、付け替え先の装着結果も確認する
                // Add an independent regeneration process so the destination's module effect is observable.
                var zeolite = ZeoliteLine();
                var recipes = zeolite.RecipesProducing(OxygenTank).Concat(zeolite.RecipesProducing(Zeolite)).Concat(new[]
                {
                    BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b302"), NewFurnace, 10,
                        new[] { Amount(PolySilicon, 2) }, new[] { Amount(BlankWafer, 1), Amount(RejectedWafer, 2) }),
                    BuildRecipe(regenerationRecipe, Furnace, 15, new[] { Amount(RejectedWafer, 5) }, new[] { Amount(PolySilicon, 5) }),
                }).ToArray();
                var sources = zeolite.SourcesFor(AirTank).Concat(zeolite.SourcesFor(Stone)).Concat(zeolite.SourcesFor(Coal))
                    .Append(new ProductionSource(Miner, PolySilicon, 60)).ToArray();
                return new ProductionCatalog(recipes, sources, zeolite.Belts, new[] { _speed, _productivity }, 1, new System.Collections.Generic.HashSet<Guid>());
            }

            #endregion
        }

        [Test]
        public void 通常工程のモジュールは再生工程に効かない()
        {
            var standard = new PlanStandardProcessSetting(Zeolite, AutoMachineChoice.Instance, new[] { _speed.ItemGuid }, ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _speed }), Plan(new[] { Target(OxygenTank, 6) }, new[] { standard }));

            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(2.4d * 301d / 1200d, regen.MachineCount, 1e-9);
        }
    }
}
