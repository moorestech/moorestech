using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using UnityEngine;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 再生工程がグラフ・合算一覧・ツリーに通常工程と別の箱・行で出ることを確かめる
    /// Verifies regeneration processes appear as boxes and rows separate from the standard process in the graph, merged list and tree
    /// </summary>
    public class RegenerationViewModelTest
    {
        [Test]
        public void グラフに再生の箱が素材の左に別キーで出て素材の箱の毎分は再生分を含む()
        {
            var graph = PlanGraphBuilder.Build(Context(true, Array.Empty<PlanNodePosition>()));

            var regen = graph.Nodes.Single(n => n.IsRegeneration);
            var standard = graph.Nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite)));
            Assert.AreEqual(Zeolite.ToNodeKey(), standard.Key, "通常工程のキーは素材のキーのまま");
            Assert.AreNotEqual(standard.Key, regen.Key);
            Assert.Less(regen.TreePosition.x, standard.TreePosition.x, "再生工程は素材の左（入力と同じ向き）");
            Assert.AreEqual(12d, standard.RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, standard.AvailablePerMinute, 1e-9, "作った 0 ＋副産物 0 ＋再生 12");
            Assert.AreEqual(0d, regen.RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, regen.AvailablePerMinute, 1e-9);
            Assert.IsTrue(standard.IsSelected);
            Assert.IsFalse(regen.IsSelected, "素材を選んでも再生の箱は強調しない");
            CollectionAssert.Contains(standard.PreviousKeys, regen.Key);
            Assert.IsTrue(graph.Edges.Any(e => e.FromKey == regen.Key && e.ToKey == standard.Key));

            // 再生の工程キーを選ぶと再生の箱だけが強調される
            // Selecting the regeneration key highlights only the regeneration box
            var context = Context(false, Array.Empty<PlanNodePosition>());
            var regenSelected = new PlanContext(context.Plan, context.Result, context.Catalog, regen.ProcessKey, false);
            var nodes = PlanGraphBuilder.Build(regenSelected).Nodes;
            Assert.IsTrue(nodes.Single(n => n.IsRegeneration).IsSelected);
            Assert.IsFalse(nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite))).IsSelected);
        }

        [Test]
        public void 保存済みの位置は通常工程にも再生工程にも当たる()
        {
            // 裁定 2026-12-04「設定と位置を持たせる」。通常と再生の位置は工程キーで分かれる
            // Ruling 2026-12-04: both keep positions, separated by process key
            var standardSaved = new Vector2(900f, 900f);
            var regenSaved = new Vector2(-700f, 300f);
            var regenKey = ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
            var graph = PlanGraphBuilder.Build(Context(false, new[] { new PlanNodePosition(ProcessKey.Standard(Zeolite), standardSaved), new PlanNodePosition(regenKey, regenSaved) }));

            Assert.AreEqual(standardSaved, graph.Nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite))).TreePosition);
            Assert.AreEqual(regenSaved, graph.Nodes.Single(n => n.ProcessKey.Equals(regenKey)).TreePosition);
        }

        [Test]
        public void 合算一覧とツリーに再生の行が出る()
        {
            var context = Context(false, Array.Empty<PlanNodePosition>());

            var merged = MergedListRowsBuilder.Build(context.Result);
            Assert.AreEqual(12d, merged.Single(r => r.Process.IsRegeneration).Process.ProducedPerMinute, 1e-9);
            Assert.AreEqual(12d, merged.Single(r => !r.Process.IsRegeneration && r.Material.Equals(Zeolite)).RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, merged.Single(r => !r.Process.IsRegeneration && r.Material.Equals(Zeolite)).AvailablePerMinute, 1e-9);

            var tree = PlanTreeBuilder.Build(context.Result, context.Plan.Targets, out var truncated).ToList();
            Assert.IsFalse(truncated);
            var regenRow = tree.Single(r => r.IsRegeneration);
            var parent = tree[tree.IndexOf(regenRow) - 1];
            Assert.AreEqual(Zeolite, parent.Material, "再生の行はゼオライトの行の子");
            Assert.AreEqual(parent.Depth + 1, regenRow.Depth);
            Assert.AreEqual(12d, regenRow.PerMinute, 1e-9);
            Assert.AreEqual(2.4d * 301d / 1200d, regenRow.MachineCount, 1e-9);
            Assert.IsFalse(regenRow.IsByproductSource, "再生の行は副産物の供給元と書かない");
            Assert.IsTrue(tree.Any(r => r.Material.Equals(SpentZeolite) && r.Depth == regenRow.Depth + 1 && r.IsCycle), "使用済みは酸素の副産物へ戻る循環で止まる");
        }

        private static PlanContext Context(bool selectZeolite, PlanNodePosition[] positions)
        {
            var catalog = ZeoliteLine();
            var plan = new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d101"), "zeolite", new[] { Target(OxygenTank, 6) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), positions);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectZeolite ? ProcessKey.Standard(Zeolite) : null, false);
        }
    }
}
