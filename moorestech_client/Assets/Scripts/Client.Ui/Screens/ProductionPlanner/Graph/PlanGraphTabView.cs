using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Client.Localization;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.NodeGraph;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// グラフタブ（素材ごとの箱・矢印の毎分とベルト本数・未収束の注意）
    /// Graph tab (one box per material, per-minute and belt count on arrows, non-convergence notice)
    /// </summary>
    public sealed class PlanGraphTabView : IProductionPlannerSection
    {
        private readonly NodeGraphView _graph;
        private readonly LocalizedLabel _notConverged;
        private readonly ProductionMaterialPresenter _materials;
        private readonly Dictionary<string, MaterialKey> _materialsByNodeKey = new();

        public PlanGraphTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _materials = materials;
            _notConverged = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.NotConverged)) { name = "production-planner-not-converged" };
            _notConverged.AddToClassList("plan-graph__warning");
            _graph = new NodeGraphView("production-planner", osCursor);
            _graph.AddToClassList("plan-graph");
            _graph.EnableNodeDrag();

            // 箱を押すと工程を選び、動かすと位置を保存する
            // A tap selects the process; a move saves the position
            _graph.OnNodeTapped.Subscribe(key =>
            {
                if (TryGetMaterial(key, out var material)) commands.SelectProcess(material);
            });
            _graph.OnNodeMoved.Subscribe(move =>
            {
                if (TryGetMaterial(move.Key, out var material)) commands.MoveNode(material, move.TreePosition);
            });
            // 下の帯（GraphFooter）より前に入れる
            // Insert before the footer (GraphFooter)
            host.Insert(0, _graph);
            host.Insert(0, _notConverged);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.Graph) return;
            var graph = PlanGraphBuilder.Build(context);
            UiDisplay.SetShown(_notConverged, graph.Status == DemandSolveStatus.NotConverged);

            // 計画が切り替わったら、同素材でも以前の押下は新しい計画へ引き継がない
            // A press from a previous plan must never act on the same material in the new plan
            var prefix = context.Plan.PlanGuid.ToString("N");
            _materialsByNodeKey.Clear();
            var nodes = new List<NodeGraphNode>();
            foreach (var node in graph.Nodes)
            {
                var key = Key(node.Key);
                _materialsByNodeKey.Add(key, node.Material);
                nodes.Add(new NodeGraphNode(key, node.TreePosition, node.PreviousKeys.Select(Key).ToArray(), PlanNodeCard.Create(node, _materials)));
            }
            var labels = new List<NodeGraphEdgeLabel>();
            foreach (var edge in graph.Edges) labels.Add(new NodeGraphEdgeLabel(Key(edge.FromKey), Key(edge.ToKey), EdgeLabel(edge)));
            var focus = 0 < graph.Nodes.Count ? NodeGraphFocus.At(graph.Nodes[0].TreePosition) : NodeGraphFocus.None;
            _graph.SetGraph(new NodeGraphContent(nodes, labels, focus));

            #region Internal

            string Key(string materialKey) => $"{prefix}/{materialKey}";

            #endregion
        }

        private bool TryGetMaterial(string key, out MaterialKey material)
        {
            if (_materialsByNodeKey.TryGetValue(key, out material)) return true;
            Debug.LogWarning($"[ProductionPlanner] node '{key}' is not in the rendered plan");
            return false;
        }

        private static VisualElement EdgeLabel(PlanGraphEdgeViewModel edge)
        {
            // 「N/分」と、アイテムの矢印なら「ベルト N本」
            // "N/min", plus "N belts" on item arrows
            var box = new VisualElement();
            box.AddToClassList("plan-graph__edge-label");
            box.Add(Line(ProductionNumberText.PerMinute(edge.PerMinute)));
            if (edge.Belt is ItemBeltLoad belts) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltCount, new[] { new LocalizationTextParam("count", belts.Belts.ToString(CultureInfo.InvariantCulture)) })));
            if (edge.Belt is NoBeltLoad) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt)));
            return box;

            #region Internal

            LocalizedLabel Line(UiText text)
            {
                var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("plan-graph__edge-label-text");
                label.AddToClassList(UiTypographyClass.TextXs);
                return label;
            }

            #endregion
        }
    }
}
