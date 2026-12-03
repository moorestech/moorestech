using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using UnityEngine;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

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
            plan = ProductionPlanEditing.SetStandardProcessSetting(plan, new PlanStandardProcessSetting(material, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply));
            Assert.AreEqual(1, plan.StandardProcesses.Count);
            plan = ProductionPlanEditing.SetStandardProcessSetting(plan, PlanStandardProcessSetting.Default(material));
            Assert.AreEqual(0, plan.StandardProcesses.Count);
        }

        [Test]
        public void 箱の位置は同じ素材なら上書きする()
        {
            var catalog = ProductionCatalogFixture.OreChain();
            var material = ProcessKey.Standard(ProductionCatalogFixture.Ingot);
            var plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>());
            Assert.IsTrue(ProductionPlanEditing.TryMoveNode(catalog, plan, material, new Vector2(1, 2), out var moved, out _));
            Assert.IsTrue(ProductionPlanEditing.TryMoveNode(catalog, moved, material, new Vector2(3, 4), out var updated, out _));
            Assert.IsTrue(updated.TryGetNodePosition(material, out var position));
            Assert.AreEqual(new Vector2(3, 4), position);
            Assert.AreEqual(1, updated.NodePositions.Count);
        }

        [Test]
        public void 同じ素材の再生設定と位置はレシピごとに更新できる()
        {
            var coal = ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
            var charcoal = ProcessKey.Regeneration(Zeolite, ZeoliteCharcoalRegenRecipe);
            var catalog = ZeoliteLineWithCharcoal();
            var source = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(OxygenTank, 60) }, Array.Empty<PlanStandardProcessSetting>());
            var charcoalPosition = new Vector2(5, 6);
            var plan = new ProductionPlanSnapshot(source.PlanGuid, source.Name, source.Targets, source.Belt, source.StandardProcesses, source.RegenerationSettings,
                new[] { new PlanNodePosition(coal, new Vector2(1, 2)), new PlanNodePosition(charcoal, charcoalPosition) });

            // 一方の変更後も、同素材の別レシピに保存された値が残る
            // Updating one recipe preserves saved values for the other recipe of the same material
            var coalPosition = new Vector2(3, 4);
            Assert.IsTrue(ProductionPlanEditing.TryMoveNode(catalog, plan, coal, coalPosition, out var edited, out _));
            Assert.AreEqual(2, edited.NodePositions.Count);
            Assert.IsTrue(edited.TryGetNodePosition(coal, out var moved));
            Assert.AreEqual(coalPosition, moved);
            Assert.IsTrue(edited.TryGetNodePosition(charcoal, out var preserved));
            Assert.AreEqual(charcoalPosition, preserved);

            edited = ProductionPlanEditing.SetModules(edited, coal, new[] { ItemA });
            edited = ProductionPlanEditing.SetModules(edited, charcoal, new[] { ItemB });
            edited = ProductionPlanEditing.SetModules(edited, coal, new[] { Guid.Empty, ItemA });
            Assert.AreEqual(2, edited.RegenerationSettings.Count);
            CollectionAssert.AreEqual(new[] { Guid.Empty, ItemA }, edited.ModulesOf(coal));
            CollectionAssert.AreEqual(new[] { ItemB }, edited.ModulesOf(charcoal));
        }
    }
}
