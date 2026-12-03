using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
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
            var context = Context(true, Array.Empty<PlanNodePosition>());
            var graph = PlanGraphBuilder.Build(context);

            var regen = graph.Nodes.Single(n => n.Result.IsRegeneration);
            var standard = graph.Nodes.Single(n => n.Result.Key.Equals(ProcessKey.Standard(Zeolite)));
            Assert.AreEqual(Zeolite.ToNodeKey(), standard.Key, "通常工程のキーは素材のキーのまま");
            Assert.AreNotEqual(standard.Key, regen.Key);
            Assert.Less(regen.TreePosition.x, standard.TreePosition.x, "再生工程は素材の左（入力と同じ向き）");
            var supply = context.Result.Edges.Single(edge => edge.Kind == PlanEdgeKind.Regeneration
                && edge.FromProcess.Equals(regen.Result.Key) && edge.ToProcess.Equals(standard.Result.Key));
            Assert.AreEqual(12d, supply.PerMinute, 1e-9);
            Assert.AreEqual(12d, standard.AvailablePerMinute, 1e-9, "作った 0 ＋副産物 0 ＋再生 12");
            Assert.AreEqual(12d, regen.AvailablePerMinute, 1e-9);
            Assert.IsTrue(standard.IsSelected);
            Assert.IsFalse(regen.IsSelected, "素材を選んでも再生の箱は強調しない");
            CollectionAssert.Contains(standard.PreviousKeys, regen.Key);
            Assert.IsTrue(graph.Edges.Any(e => e.FromKey == regen.Key && e.ToKey == standard.Key));

            // 再生の工程キーを選ぶと再生の箱だけが強調される
            // Selecting the regeneration key highlights only the regeneration box
            var regenSelected = new PlanContext(context.Plan, context.Result, context.Catalog, regen.Result.Key, false);
            var nodes = PlanGraphBuilder.Build(regenSelected).Nodes;
            Assert.IsTrue(nodes.Single(n => n.Result.IsRegeneration).IsSelected);
            Assert.IsFalse(nodes.Single(n => n.Result.Key.Equals(ProcessKey.Standard(Zeolite))).IsSelected);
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

            Assert.AreEqual(standardSaved, graph.Nodes.Single(n => n.Result.Key.Equals(ProcessKey.Standard(Zeolite))).TreePosition);
            Assert.AreEqual(regenSaved, graph.Nodes.Single(n => n.Result.Key.Equals(regenKey)).TreePosition);
        }

        [Test]
        public void 合算一覧とツリーに再生の行が出る()
        {
            var context = Context(false, Array.Empty<PlanNodePosition>());

            var merged = MergedListRowsBuilder.Build(context.Result);
            Assert.AreEqual(12d, merged.Single(r => r.Process.IsRegeneration).Process.ProducedPerMinute, 1e-9);
            Assert.AreEqual(12d, merged.Single(r => !r.Process.IsRegeneration && r.Material.Equals(Zeolite)).AvailablePerMinute, 1e-9);

            var tree = PlanTreeBuilder.Build(context.Result, context.Plan.Targets, out var truncated).ToList();
            Assert.IsFalse(truncated);
            var regenRow = tree.Single(r => r.Process.IsRegeneration);
            var parent = tree[tree.IndexOf(regenRow) - 1];
            Assert.AreEqual(Zeolite, parent.Material, "再生の行はゼオライトの行の子");
            Assert.AreEqual(parent.Depth + 1, regenRow.Depth);
            Assert.AreEqual(12d, regenRow.PerMinute, 1e-9);
            Assert.AreEqual(2.4d * 301d / 1200d, regenRow.MachineCount, 1e-9);
            Assert.IsFalse(regenRow.IsByproductSource, "再生の行は副産物の供給元と書かない");
            Assert.IsTrue(tree.Any(r => r.Material.Equals(SpentZeolite) && r.Depth == regenRow.Depth + 1 && r.IsCycle), "使用済みは酸素の副産物へ戻る循環で止まる");
        }

        [Test]
        public void 再生の副産物は専用の札を持ち祖先の設備を重複計上しない()
        {
            // 目標2つから回収するので、使用済み品の枝が片方の祖先を指してももう一方へ分岐できる
            // Two targets supply spent material, so the tree can follow one ancestor reference and one independent supplier.
            var recipes = new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 2), Amount(PolySilicon, 2) },
                    new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b303"), Crusher, 10, new[] { Amount(Zeolite, 1), Amount(PolySilicon, 1) },
                    new[] { Amount(BlankWafer, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1) },
                    new[] { Amount(Zeolite, 1), Amount(PolySilicon, 1) }),
            };
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Zeolite, 60),
                new ProductionSource(Miner, PolySilicon, 60) });
            var plan = Plan(new[] { Target(OxygenTank, 1), Target(BlankWafer, 1) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var tree = PlanTreeBuilder.Build(result, plan.Targets, out _);

            var oxygenTree = tree.Skip(1).TakeWhile(row => 0 < row.Depth).ToArray();
            var regeneration = oxygenTree.Where(row => row.Depth == 2 && row.Process.IsRegeneration).ToArray();
            Assert.AreEqual(2, regeneration.Length);
            Assert.IsFalse(regeneration[0].IsByproductSource, "ゼオライトへの再生の辺");
            Assert.IsTrue(regeneration[1].IsByproductSource, "シリコンへの副産物の辺");

            var root = tree.First();
            Assert.AreEqual(OxygenTank, root.Material);
            Assert.Greater(root.MachineCount, 0d);
            var references = oxygenTree.Where(row => row.Material.Equals(OxygenTank)).ToArray();
            Assert.IsNotEmpty(references);
            Assert.IsTrue(references.All(row => row.IsAncestorReference && row.MachineCount == 0d));
            Assert.IsTrue(oxygenTree.Any(row => row.Material.Equals(BlankWafer) && 0d < row.MachineCount));
        }

        private static PlanContext Context(bool selectZeolite, PlanNodePosition[] positions)
        {
            var catalog = ZeoliteLine();
            var plan = new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d101"), "zeolite", new[] { Target(OxygenTank, 6) }, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), positions);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectZeolite ? ProcessKey.Standard(Zeolite) : null, false);
        }
    }
}
