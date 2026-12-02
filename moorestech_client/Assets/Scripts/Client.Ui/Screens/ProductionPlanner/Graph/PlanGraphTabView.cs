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
        private System.Guid? _shownPlan;
        private ProductionPlanResult _shownResult;
        private NodeGraphContent _shownContent;
        private readonly ProductionMaterialPresenter _materials;
        private readonly Dictionary<string, MaterialKey> _materialsByNodeKey = new();

        public PlanGraphTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _materials = materials;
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
            var graph = PlanGraphBuilder.Build(context);
            var reuseElements = _shownPlan == context.Plan.PlanGuid && _shownResult == context.Result;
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
                var previous = reuseElements ? _shownContent.Nodes[nodes.Count] : null;
                var card = reuseElements ? previous.Card : PlanNodeCard.Create(node, _materials);
                if (reuseElements) card.EnableInClassList("plan-node-card--selected", node.IsSelected);
                nodes.Add(new NodeGraphNode(key, node.TreePosition, previous?.PreviousKeys ?? node.PreviousKeys.Select(Key).ToArray(), card));
            }
            var labels = new List<NodeGraphEdgeLabel>();
            if (!reuseElements)
                foreach (var edge in graph.Edges) labels.Add(new NodeGraphEdgeLabel(Key(edge.FromKey), Key(edge.ToKey), EdgeLabel(edge)));
            var focus = 0 < graph.Nodes.Count ? NodeGraphFocus.At(graph.Nodes[0].TreePosition) : NodeGraphFocus.None;
            _shownContent = new NodeGraphContent(nodes, reuseElements ? _shownContent.EdgeLabels : labels, focus);
            _shownResult = context.Result;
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
                // 「N/分」と、アイテムの矢印なら「ベルト N本」
                // "N/min", plus "N belts" on item arrows
                var box = new VisualElement();
                box.AddToClassList("plan-graph__edge-label");
                box.Add(Line(ProductionNumberText.PerMinute(edge.PerMinute)));
                if (edge.Belt is ItemBeltLoad belts) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltCount, new[] { new LocalizationTextParam("count", belts.Belts.ToString(CultureInfo.InvariantCulture)) })));
                if (edge.Belt is NoBeltLoad) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt)));
                return box;
            }

            #endregion
        }

    }
}
