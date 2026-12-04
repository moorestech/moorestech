using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using NUnit.Framework;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;
using VContainer;

namespace Client.Tests.ProductionPlan
{
    public class ClientProductionPlanStoreTest
    {
        [Test]
        public void 本番と同じ型登録で計画ストアを解決できる()
        {
            var builder = new ContainerBuilder();
            builder.Register<ClientProductionPlanStore>(Lifetime.Singleton);
            using var container = builder.Build();

            var store = container.Resolve<ClientProductionPlanStore>();
            Assert.AreSame(store, container.Resolve<ClientProductionPlanStore>());
            Assert.IsFalse(store.HasCompleteList);
        }

        [Test]
        public void 届いた一覧で丸ごと差し替え通知する()
        {
            var store = new ClientProductionPlanStore();
            var received = new List<int>();
            using var subscription = store.Plans.Subscribe(plans => received.Add(plans.Count));
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var plan = new ProductionPlanSnapshot(planGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());

            var second = new ProductionPlanSnapshot(Guid.NewGuid(), "銅", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
            store.Apply(new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(plan), ProductionPlanWireWriter.ToWire(second) });
            Assert.AreEqual(second.PlanGuid, store.Plans.Value[1].PlanGuid);
            Assert.IsTrue(store.HasCompleteList);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanSnapshotConverter"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("incomplete production plan list"));
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(second), null });
            Assert.IsFalse(store.HasCompleteList);
            var stored = store.Plans.Value[0];
            Assert.AreEqual(planGuid, stored.PlanGuid);
            Assert.AreEqual(plan.Name, stored.Name);

            store.Apply(Array.Empty<ProductionPlanMessagePack>());

            CollectionAssert.AreEqual(new[] { 0, 2, 2, 0 }, received);
            Assert.IsEmpty(store.Plans.Value);
        }
    }
}
