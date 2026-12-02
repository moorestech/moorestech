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
    /// 素材ごとに箱を表示／矢印に毎分量・ベルト数／未収束を通知
    /// One box per material / Rates and belt counts on arrows / Flag non-convergence.
    /// </summary>
    public sealed class PlanGraphTabView : IProductionPlannerSection
    {
        private readonly NodeGraphView _graph;
        private System.Guid? _shownPlan;
        private ProductionPlanResult _shownResult;
        private PlanGraphViewModel _shownGraph;
        private NodeGraphContent _shownContent;
        private readonly ProductionMaterialPresenter _materials;
        private readonly Dictionary<string, MaterialKey> _materialsByNodeKey = new();

        public PlanGraphTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _materials = materials;
            _graph = new NodeGraphView("production-planner", osCursor);
            _graph.AddToClassList("plan-graph");
            _graph.EnableNodeDrag();

            // タップで工程選択、移動で位置保存
            // Tap to select a process, move to save its position.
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

            #region Internal

            bool TryGetMaterial(string key, out MaterialKey material)
            {
                if (_materialsByNodeKey.TryGetValue(key, out material)) return true;
                Debug.LogWarning($"[ProductionPlanner] node '{key}' is not in the rendered plan");
                return false;
            }

            #endregion
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.Graph) return;
            if (_shownPlan == context.Plan.PlanGuid && _shownResult == context.Result)
            {
                UpdateRetainedNodes(context);
                return;
            }

            var graph = PlanGraphBuilder.Build(context);
            if (_shownPlan != context.Plan.PlanGuid)
            {
                _shownPlan = context.Plan.PlanGuid;
                _graph.ResetInitialFocus();
            }

            // 計画が切り替わったら、同素材でも以前の押下は新しい計画へ引き継がない
            // A press from a previous plan must never act on the same material in the new plan
            var prefix = context.Plan.PlanGuid.ToString("N");
            _materialsByNodeKey.Clear();
            var nodes = new List<NodeGraphNode>();
            foreach (var node in graph.Nodes)
            {
                var key = Key(node.Key);
                _materialsByNodeKey.Add(key, node.Material);
                var card = PlanNodeCard.Create(node, _materials);
                nodes.Add(new NodeGraphNode(key, node.TreePosition, node.PreviousKeys.Select(Key).ToArray(), card));
            }
            var labels = new List<NodeGraphEdgeLabel>();
            foreach (var edge in graph.Edges) labels.Add(new NodeGraphEdgeLabel(Key(edge.FromKey), Key(edge.ToKey), EdgeLabel(edge), true));
            var focus = 0 < graph.Nodes.Count ? NodeGraphFocus.At(graph.Nodes[0].TreePosition) : NodeGraphFocus.None;
            _shownResult = context.Result;
            _shownGraph = graph;
            _shownContent = new NodeGraphContent(nodes, labels, focus);
            _graph.SetGraph(_shownContent);

            #region Internal

            string Key(string materialKey) => $"{prefix}/{materialKey}";

            LocalizedLabel Line(UiText text)
            {
                var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("plan-graph__edge-label-text");
                label.AddToClassList(UiTypographyClass.TextXs);
                return label;
            }

            VisualElement EdgeLabel(PlanGraphEdgeViewModel edge)
            {
                // 毎分量とアイテムのベルト数
                // Show rates and item belt counts.
                var box = new VisualElement();
                box.AddToClassList("plan-graph__edge-label");
                box.Add(Line(ProductionNumberText.PerMinute(edge.PerMinute)));
                if (edge.Belt is ItemBeltLoad belts) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltCount, new[] { new LocalizationTextParam("count", belts.Belts.ToString(CultureInfo.InvariantCulture)) })));
                if (edge.Belt is NoBeltLoad) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt)));
                return box;
            }

            #endregion
        }

        private void UpdateRetainedNodes(PlanContext context)
        {
            var selected = PlanGraphBuilder.SelectedMaterial(context);
            var savedPositions = context.Plan.NodePositions.ToDictionary(node => node.Material, node => node.Position);
            NodeGraphNode[] moved = null;
            for (var i = 0; i < _shownContent.Nodes.Count; i++)
            {
                var node = _shownContent.Nodes[i];
                var model = _shownGraph.Nodes[i];
                node.Card.EnableInClassList("plan-node-card--selected", selected.HasValue && selected.Value.Equals(model.Material));

                // 位置確定では自動配置と経路を共有し、変わった箱だけを新しい座標へ置く
                // Reuse auto layout and routes on position confirmations and replace only moved nodes
                var position = savedPositions.TryGetValue(model.Material, out var saved) ? saved : model.AutomaticTreePosition;
                if (node.TreePosition == position) continue;
                moved ??= _shownContent.Nodes.ToArray();
                moved[i] = new NodeGraphNode(node.Key, position, node.PreviousKeys, node.Card);
            }

            // silent-ok: 位置が同じなら確定を再描画しない / 現在の箱と選択表示が正しい
            if (moved == null) return;
            _shownContent = new NodeGraphContent(moved, _shownContent.EdgeLabels, NodeGraphFocus.At(moved[0].TreePosition));
            _graph.SetGraph(_shownContent);
        }
    }
}
