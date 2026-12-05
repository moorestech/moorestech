using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;

namespace Client.Tests.Ui.State.ProductionPlanner
{
    public class ProductionPlannerSelectionTest
    {
        private static readonly ProductionPlanSnapshot First = ProductionPlanEditing.CreateEmpty(Guid.Parse("20000000-0000-4000-8000-000000000001"), "a");
        private static readonly ProductionPlanSnapshot Second = ProductionPlanEditing.CreateEmpty(Guid.Parse("20000000-0000-4000-8000-000000000002"), "b");

        [Test]
        public void 選んだ計画があればそれを返す()
        {
            var session = new ProductionPlannerSession();
            session.SelectPlan(Second.PlanGuid);
            Assert.IsTrue(ProductionPlannerSelection.TryResolve(new[] { First, Second }, session, out var plan));
            Assert.AreSame(Second, plan);
        }

        [Test]
        public void 選んだ計画が消えたら先頭を選んだことにする()
        {
            var session = new ProductionPlannerSession();
            session.SelectPlan(Guid.Parse("20000000-0000-4000-8000-000000000009"));
            Assert.IsTrue(ProductionPlannerSelection.TryResolve(new[] { First, Second }, session, out var plan));
            Assert.AreSame(First, plan);
        }

        [Test]
        public void 計画が無ければ選べない()
        {
            Assert.IsFalse(ProductionPlannerSelection.TryResolve(Array.Empty<ProductionPlanSnapshot>(), new ProductionPlannerSession(), out _));
        }
    }
}
