using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using NUnit.Framework;
using UnityEngine;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class PlanGraphBuilderTest
    {
        [Test]
        public void 目標を右端に原料ほど左の列へ並べ矢印は供給側から使う側()
        {
            var graph = PlanGraphBuilder.Build(Context(Array.Empty<PlanNodePosition>()));
            var ingot = graph.Nodes.Single(n => n.Material.Equals(Ingot));
            var dust = graph.Nodes.Single(n => n.Material.Equals(Dust));
            var ore = graph.Nodes.Single(n => n.Material.Equals(Ore));
            Assert.AreEqual(0f, ingot.TreePosition.x);
            Assert.AreEqual(-PlanGraphAutoLayout.ColumnWidth, dust.TreePosition.x);
            Assert.AreEqual(-PlanGraphAutoLayout.ColumnWidth * 2f, ore.TreePosition.x);
            CollectionAssert.AreEqual(new[] { dust.Key }, ingot.PreviousKeys);
            Assert.AreEqual(15d, graph.Edges.Single(e => e.FromKey == dust.Key && e.ToKey == ingot.Key).PerMinute, 1e-9);
        }

        [Test]
        public void 保存位置にある別の箱を自動配置で避ける()
        {
            var graph = PlanGraphBuilder.Build(Context(new[] { new PlanNodePosition(ProcessKey.Standard(Dust), Vector2.zero) }));
            Assert.AreEqual(Vector2.zero, graph.Nodes.Single(n => n.Material.Equals(Dust)).TreePosition);
            Assert.AreNotEqual(Vector2.zero, graph.Nodes.Single(n => n.Material.Equals(Ingot)).TreePosition);
        }

        [Test]
        public void 手で動かした箱は保存した位置に置く()
        {
            var graph = PlanGraphBuilder.Build(Context(new[] { new PlanNodePosition(ProcessKey.Standard(Dust), new Vector2(50f, 60f)) }));
            Assert.AreEqual(new Vector2(50f, 60f), graph.Nodes.Single(n => n.Material.Equals(Dust)).TreePosition);
        }

        [Test]
        public void 循環しても列の深さは素材数で頭打ちになる()
        {
            var plan = Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var catalog = TankCycle();
            var graph = PlanGraphBuilder.Build(new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, null, false));
            Assert.IsTrue(graph.Nodes.All(n => -PlanGraphAutoLayout.ColumnWidth * graph.Nodes.Count <= n.TreePosition.x));
        }

        private static PlanContext Context(PlanNodePosition[] nodes)
        {
            var catalog = OreChain();
            var basePlan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>());
            var plan = new ProductionPlanSnapshot(basePlan.PlanGuid, basePlan.Name, basePlan.Targets, basePlan.Belt, basePlan.StandardProcesses, basePlan.RegenerationSettings, nodes);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, null, false);
        }
    }
}
