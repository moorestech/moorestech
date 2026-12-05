using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens.Research;
using Client.Ui.Content;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Core.Master;
using NUnit.Framework;
using UnityEngine.UIElements;
using UnityEngine;
using Fixture = Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の L1 用の VM と表示素材
    /// View models and display material for planner L1 tests
    /// </summary>
    public static class ProductionPlannerScreenTestKit
    {
        public static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");

        public static GameContentPresentation LoadMasterAndContent(Texture2D texture) => ResearchScreenTestKit.LoadMasterAndContent(texture);

        // 目標はインゴット毎分30個
        // Target 30 ingots per minute.
        public static ProductionPlannerViewModel OreChainPlan(ProductionPlannerTab tab, bool showPower) => Build(tab, showPower, false, 30d, 1, 2);

        // 同じ計画で目標の工程（インゴット）を押した状態
        // The same plan with the target process (ingot) selected
        public static ProductionPlannerViewModel OreChainPlanWithSelectedTarget() => Build(ProductionPlannerTab.Graph, false, true, 30d, 1, 2);

        public static ProductionPlannerViewModel TargetRate(double perMinute) => Build(ProductionPlannerTab.Graph, false, false, perMinute, 1, 2);

        public static ProductionPlannerViewModel FullSideColumn() => Build(ProductionPlannerTab.Graph, false, true, 30d, 32, 16);

        public static void AssertCandidateCountsFit(VisualElement view)
        {
            var buttons = view.Query<Button>(className: "plan-side__candidate").ToList();
            Assert.IsTrue(buttons.Any(button => button.name == "production-planner-candidate-auto"));
            Assert.IsTrue(buttons.Any(button => button.name == "production-planner-candidate-0"));

            // 実際に描画した台数ラベルの四辺を、そのラベルを持つボタンと照合する
            // Compare all four edges of each rendered count label with its own button
            foreach (var button in buttons)
            {
                var label = button.Q<Label>(className: "plan-side__candidate-count");
                Assert.IsNotNull(label, button.name);
                var count = label.worldBound;
                var bounds = button.worldBound;
                var message = $"{button.name}: label {count}, button {bounds}";
                Assert.Greater(count.width, 0f, message);
                Assert.Greater(count.height, 0f, message);
                Assert.GreaterOrEqual(count.xMin, bounds.xMin, message);
                Assert.GreaterOrEqual(count.yMin, bounds.yMin, message);
                Assert.LessOrEqual(count.xMax, bounds.xMax, message);
                Assert.LessOrEqual(count.yMax, bounds.yMax, message);
            }
        }

        private static ProductionPlannerViewModel Build(ProductionPlannerTab tab, bool showPower, bool selectTarget, double perMinute, int targetCount, int slots)
        {
            // 先頭3品目と3機械で鉱石系列を作る
            // Build the ore chain from the first three items and machines.
            var items = MasterHolder.ItemMaster.GetItemAllIds().Take(3).Select(MasterHolder.ItemMaster.GetItemGuid).ToArray();
            var blocks = MasterHolder.BlockMaster.Blocks.Data.Take(3).Select(b => b.BlockGuid).ToArray();
            var ore = MaterialKey.Item(items[0]);
            var dust = MaterialKey.Item(items[1]);
            var ingot = MaterialKey.Item(items[2]);
            var miner = Machine(blocks[0], 50, 0);
            var crusher = Machine(blocks[1], 40, 0);
            var furnace = Machine(blocks[2], 30, slots);
            // 3 品目を解放済みにする（右の列の品目一覧に粉・鉱石が並ぶ。目標のインゴットは外れる）
            // Unlock the three items (the side-column item list shows dust and ore; the target ingot is excluded)
            var recipes = new[]
            {
                Fixture.BuildRecipe(Fixture.CrushRecipe, crusher, 4, new[] { Fixture.Amount(ore, 1) }, new[] { Fixture.Amount(dust, 2) }),
                Fixture.BuildRecipe(Fixture.SmeltRecipe, furnace, 8, new[] { Fixture.Amount(dust, 1) }, new[] { Fixture.Amount(ingot, 2) }),
            };
            var catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(miner, ore, 60) }, new[] { new ProductionBelt(blocks[0], 0, 120) }, Array.Empty<ProductionModule>(), 1, new System.Collections.Generic.HashSet<Guid> { ore.Guid, dust.Guid, ingot.Guid });
            var targets = MasterHolder.ItemMaster.GetItemAllIds().Select(MasterHolder.ItemMaster.GetItemGuid).Where(id => id != ingot.Guid).Prepend(ingot.Guid).Take(targetCount).Select(id => new PlanTarget(id, perMinute)).ToArray();
            var plan = new ProductionPlanSnapshot(PlanGuid, "Iron", targets, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectTarget ? ProcessKey.Standard(ingot) : null, showPower);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(PlanGuid, "Iron", true) }, context, tab);

            #region Internal

            ProductionMachine Machine(Guid blockGuid, double watts, int slots)
            {
                return new ProductionMachine(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);
            }

            #endregion
        }

        internal sealed class FixedCatalogLookup : IProductionCatalogLookup
        {
            private readonly ProductionCatalog _catalog;

            public FixedCatalogLookup(ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
