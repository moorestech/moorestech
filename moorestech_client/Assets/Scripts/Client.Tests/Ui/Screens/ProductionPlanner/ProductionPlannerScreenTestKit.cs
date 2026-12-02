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

        // 鉱石チェーン（インゴット 30/分: 炉 2 台・粉砕機 0.5 台・採掘機 0.125 台・電力 150）
        // Ore chain (ingot 30/min: 2 furnaces, 0.5 crusher, 0.125 miner, 150 power)
        public static ProductionPlannerViewModel OreChainPlan(ProductionPlannerTab tab, bool showPower) => Build(tab, showPower, false, 30d, 1, 2);

        // 同じ計画で目標の工程（インゴット）を押した状態
        // The same plan with the target process (ingot) selected
        public static ProductionPlannerViewModel OreChainPlanWithSelectedTarget() => Build(ProductionPlannerTab.Graph, false, true, 30d, 1, 2);

        public static ProductionPlannerViewModel TargetRate(double perMinute) => Build(ProductionPlannerTab.Graph, false, false, perMinute, 1, 2);

        public static ProductionPlannerViewModel FullSideColumn() => Build(ProductionPlannerTab.Graph, false, true, 30d, 32, 16);

        private static ProductionPlannerViewModel Build(ProductionPlannerTab tab, bool showPower, bool selectTarget, double perMinute, int targetCount, int slots)
        {
            // テスト mod の先頭のアイテム 3 つとブロック 3 つを鉱石・粉・インゴットと採掘機・粉砕機・炉に当てる
            // Map the test mod's first three items and blocks onto ore, dust, ingot and miner, crusher, furnace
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
            var catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(miner, ore, 60) }, new[] { new ProductionBelt(blocks[0], MasterHolder.BlockMaster.GetBlockId(blocks[0]), 0, 120) }, Array.Empty<ProductionModule>(), 1, new System.Collections.Generic.HashSet<Guid> { ore.Guid, dust.Guid, ingot.Guid });
            var targets = MasterHolder.ItemMaster.GetItemAllIds().Select(MasterHolder.ItemMaster.GetItemGuid).Where(id => id != ingot.Guid).Prepend(ingot.Guid).Take(targetCount).Select(id => new PlanTarget(id, perMinute)).ToArray();
            var plan = new ProductionPlanSnapshot(PlanGuid, "Iron", targets, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectTarget, ingot, showPower);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(PlanGuid, "Iron", true) }, new PlanReadyState(context), tab);
        }

        private static ProductionMachine Machine(Guid blockGuid, double watts, int slots)
        {
            return new ProductionMachine(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);
        }
    }
}
