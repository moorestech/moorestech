using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class TargetPickerRowsBuilderTest
    {
        [SetUp]
        public void LoadMaster()
        {
            // 品目の並びと名前は forUnitTest のマスタから取る
            // Item order and names come from the forUnitTest master
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 目標にできる品目だけをマスタの順に並べ既にある目標と検索に合わないものを外す()
        {
            // マスタの最初の 2 品目を、解放済みで採掘機が掘る品目にする
            // Make the first two master items unlocked and mined
            var items = MasterHolder.ItemMaster.GetItemAllIds().Take(2).Select(id => MasterHolder.ItemMaster.GetItemMaster(id).ItemGuid).ToArray();
            var first = Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(items[0]);
            var second = Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(items[1]);
            var catalog = new ProductionCatalog(Array.Empty<ProductionRecipe>(), new[] { new ProductionSource(Miner, first, 60), new ProductionSource(Miner, second, 60) }, Array.Empty<ProductionBelt>(), Array.Empty<ProductionModule>(), 1, new HashSet<Guid>(items));
            var plan = Plan(new[] { Target(first, 10) }, Array.Empty<Client.Game.InGame.ProductionPlan.Model.PlanProcessSetting>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, false, first, false);

            CollectionAssert.AreEqual(new[] { items[1] }, TargetPickerRowsBuilder.Build(context, string.Empty).Select(r => r.ItemGuid).ToArray(), "既にある目標は出ない");
            CollectionAssert.IsEmpty(TargetPickerRowsBuilder.Build(context, "zz-no-such-item-zz"), "検索に合わない品目は出ない");
        }
    }
}
