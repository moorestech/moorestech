using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanEditingTest
    {
        private static readonly Guid ItemA = Guid.Parse("00000000-0000-0000-0000-00000000a001");
        private static readonly Guid ItemB = Guid.Parse("00000000-0000-0000-0000-00000000a002");

        [Test]
        public void 目標の追加は同じアイテムなら足さず毎分量の変更と削除ができる()
        {
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            plan = ProductionPlanEditing.AddTarget(plan, ItemA, 10);
            plan = ProductionPlanEditing.AddTarget(plan, ItemA, 10);
            plan = ProductionPlanEditing.AddTarget(plan, ItemB, 10);
            Assert.AreEqual(2, plan.Targets.Count);

            plan = ProductionPlanEditing.SetTargetPerMinute(plan, ItemB, 45);
            Assert.AreEqual(45d, plan.Targets.Single(t => t.ItemGuid == ItemB).PerMinute);

            plan = ProductionPlanEditing.RemoveTarget(plan, ItemA);
            Assert.AreEqual(ItemB, plan.Targets.Single().ItemGuid);
        }

        [Test]
        public void 工程の設定は既定へ戻すと一覧から消える()
        {
            var material = MaterialKey.Item(ItemA);
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            plan = ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply));
            Assert.AreEqual(1, plan.Processes.Count);
            plan = ProductionPlanEditing.SetProcessSetting(plan, PlanProcessSetting.Default(material));
            Assert.AreEqual(0, plan.Processes.Count);
        }

        [Test]
        public void 箱の位置は同じ素材なら上書きする()
        {
            var catalog = ProductionCatalogFixture.OreChain();
            var material = ProcessKey.Standard(ProductionCatalogFixture.Ingot);
            var plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 10) }, Array.Empty<PlanProcessSetting>());
            Assert.IsTrue(ProductionPlanEditing.TryMoveNode(catalog, plan, material, new Vector2(1, 2), out var moved, out _));
            Assert.IsTrue(ProductionPlanEditing.TryMoveNode(catalog, moved, material, new Vector2(3, 4), out var updated, out _));
            Assert.IsTrue(updated.TryGetNodePosition(material, out var position));
            Assert.AreEqual(new Vector2(3, 4), position);
            Assert.AreEqual(1, updated.NodePositions.Count);
        }
    }
}
