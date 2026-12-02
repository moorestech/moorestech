using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using NUnit.Framework;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;

namespace Client.Tests.ProductionPlan
{
    public class ClientProductionPlanStoreTest
    {
        [Test]
        public void 届いた一覧で丸ごと差し替え通知する()
        {
            var store = new ClientProductionPlanStore();
            var received = new List<int>();
            using var subscription = store.Plans.Subscribe(plans => received.Add(plans.Count));
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var plan = new ProductionPlanSnapshot(planGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());

            store.Apply(new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(plan) });
            Assert.IsTrue(store.TryGetPlan(planGuid, out var stored));
            Assert.AreEqual(plan.Name, stored.Name);

            store.Apply(Array.Empty<ProductionPlanMessagePack>());

            CollectionAssert.AreEqual(new[] { 0, 1, 0 }, received);
            Assert.IsFalse(store.TryGetPlan(planGuid, out _));
        }
    }
}
