using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Game.ProductionPlan;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanEditGuardTest
    {
        [Test]
        public void 未解放と機械で作れない品目と目標の上限を理由つきで弾く()
        {
            // インゴットは解放済みで作れる、鉱滓は解放済みだが作り方が無い、粉は未解放
            // Ingot is unlocked and makeable, slag is unlocked with no way to make it, dust is locked
            var source = OreChain();
            var catalog = new ProductionCatalog(source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList(), source.SourcesFor(Ore), source.Belts, source.Modules, 1, new HashSet<Guid> { Ingot.Guid, Slag.Guid, Ore.Guid });
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            Assert.IsTrue(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Ingot.Guid, out _));
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Dust.Guid, out var locked));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetLocked, locked);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Slag.Guid, out var notProducible));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetNotProducible, notProducible);

            for (var i = 0; i < ProductionPlanValidator.MaxTargets; i++) plan = ProductionPlanEditing.AddTarget(plan, Guid.NewGuid(), 1);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Ingot.Guid, out var full));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetsFull, full);
        }

        [Test]
        public void 名前の長さと計画の数はサーバーの上限で弾く()
        {
            Assert.IsTrue(ProductionPlanEditGuard.TryAcceptName(new string('a', ProductionPlanValidator.MaxNameLength), out _));
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptName(new string('a', ProductionPlanValidator.MaxNameLength + 1), out var name));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanNameTooLong, name);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptNewPlan(ProductionPlanValidator.MaxPlans, out var count));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTooMany, count);
        }
    }
}
