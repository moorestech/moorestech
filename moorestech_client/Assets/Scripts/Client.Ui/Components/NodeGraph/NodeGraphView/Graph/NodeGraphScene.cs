using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// キャンバス上の線・ラベル・ノードの包みを組む
    /// Builds lines, labels and node wrappers on the canvas
    /// </summary>
    internal sealed class NodeGraphScene
    {
        private readonly VisualElement _canvas;
        private readonly NodeGraphEdgeLayer _edgeLayer = new();
        private readonly VisualElement _labelLayer = new() { pickingMode = PickingMode.Ignore };
        private readonly Dictionary<VisualElement, string> _keyByWrapper = new();
        private readonly Dictionary<string, VisualElement> _wrapperByKey = new();
        private readonly Dictionary<string, Vector2> _pointByKey = new();
        private readonly NodeGraphEdgeRoutes _routes;
        private NodeGraphCanvasBounds _bounds;

        public NodeGraphScene(VisualElement canvas)
        {
            _canvas = canvas;
            _routes = new NodeGraphEdgeRoutes(_edgeLayer);
            _canvas.Add(_edgeLayer);
            _labelLayer.AddToClassList("node-graph__label-layer");
            _canvas.Add(_labelLayer);
            ApplyBounds(NodeGraphGeometry.ComputeCanvasBounds(Array.Empty<Vector2>(), NodeGraphGeometry.CanvasPadding));
        }

        public bool HasNodes => 0 < _keyByWrapper.Count;

        internal void SetContent(NodeGraphContent content, NodeGraphContent previous)
        {
            // 枠と経路が同じなら位置だけを確定する。境界の変化は全点の座標に影響する
            // Commit only positions for retained elements; a changed origin affects all canvas points.
            if (previous != null && content.HasSameElements(previous) && _wrapperByKey.Count == content.Nodes.Count)
            {
                var bounds = NodeGraphGeometry.ComputeCanvasBounds(content.Nodes.Select(node => node.TreePosition).ToArray(), NodeGraphGeometry.CanvasPadding);
                if (bounds.Width != _bounds.Width || bounds.Height != _bounds.Height || bounds.OffsetX != _bounds.OffsetX || bounds.OffsetY != _bounds.OffsetY)
                    ApplyBounds(bounds);
                foreach (var node in content.Nodes)
                    if (_pointByKey[node.Key] != ToCanvasPoint(node.TreePosition)) TryMoveNode(node.Key, node.TreePosition);
                return;
            }
            Rebuild(content.Nodes, content.EdgeLabels);
        }

        public void Rebuild(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> labels)
        {
            // 前の包み・ラベルを外し、重複キーを除いたノードの境界を決める
            // Remove previous wrappers and labels, then size the canvas from the de-duplicated nodes
            foreach (var wrapper in _keyByWrapper.Keys) wrapper.RemoveFromHierarchy();
            _keyByWrapper.Clear();
            _wrapperByKey.Clear();
            _pointByKey.Clear();
            _routes.Clear();
            _labelLayer.Clear();
            var labeled = new HashSet<(string, string)>();
            foreach (var label in labels) labeled.Add((label.FromKey, label.ToKey));
            var placed = new List<NodeGraphNode>();
            var keys = new HashSet<string>();
            foreach (var node in nodes)
            {
                if (!keys.Add(node.Key))
                {
                    Debug.LogError($"[NodeGraphView] duplicate node key '{node.Key}' is not placed");
                    continue;
                }
                placed.Add(node);
            }
            var positions = new List<Vector2>();
            foreach (var node in placed) positions.Add(node.TreePosition);
            ApplyBounds(NodeGraphGeometry.ComputeCanvasBounds(positions, NodeGraphGeometry.CanvasPadding));

            // 点の表を作り、線・ノード・ラベルを置く
            // Build the point table, then place lines, nodes and labels
            foreach (var node in placed) _pointByKey[node.Key] = ToCanvasPoint(node.TreePosition);
            foreach (var node in placed) AddLines(node);
            foreach (var node in placed) AddWrapper(node);
            foreach (var label in labels) AddLabel(label);
            _routes.Publish();

            #region Internal

            void AddLines(NodeGraphNode node)
            {
                foreach (var previousKey in node.PreviousKeys)
                {
                    if (_pointByKey.ContainsKey(previousKey))
                    {
                        if (!labeled.Contains((previousKey, node.Key))) _routes.Add(node.Key, previousKey, null, _pointByKey);
                        continue;
                    }
                    Debug.LogError($"[NodeGraphView] node '{node.Key}' refers to missing previous key '{previousKey}'; the line is not drawn");
                }
            }

            void AddWrapper(NodeGraphNode node)
            {
                var wrapper = new VisualElement { pickingMode = PickingMode.Ignore };
                wrapper.AddToClassList("node-graph__node");
                wrapper.Add(node.Card);
                _canvas.Add(wrapper);
                _keyByWrapper.Add(wrapper, node.Key);
                _wrapperByKey.Add(node.Key, wrapper);
                SetPosition(wrapper, _pointByKey[node.Key]);
            }

            void AddLabel(NodeGraphEdgeLabel label)
            {
                if (!_pointByKey.ContainsKey(label.FromKey) || !_pointByKey.ContainsKey(label.ToKey))
                {
                    Debug.LogError($"[NodeGraphView] edge label '{label.FromKey}' -> '{label.ToKey}' refers to a missing node; not placed");
                    return;
                }
                var holder = new VisualElement { pickingMode = PickingMode.Ignore };
                holder.AddToClassList("node-graph__edge-label");
                IgnorePicking(label.Label);
                holder.Add(label.Label);
                _labelLayer.Add(holder);
                _routes.Add(label.FromKey, label.ToKey, holder, _pointByKey);
            }

            void IgnorePicking(VisualElement element)
            {
                element.pickingMode = PickingMode.Ignore;
                foreach (var child in element.Children()) IgnorePicking(child);
            }

            #endregion
        }

        public bool TryMoveNode(string key, Vector2 treePosition)
        {
            if (!_wrapperByKey.TryGetValue(key, out var wrapper)) return false;
            var point = ToCanvasPoint(treePosition);
            _pointByKey[key] = point;
            SetPosition(wrapper, point);
            _routes.Move(key, _pointByKey);
            return true;
        }

        public bool TryGetTreePosition(string key, out Vector2 treePosition)
        {
            if (!_pointByKey.TryGetValue(key, out var point))
            {
                treePosition = default;
                return false;
            }
            treePosition = new Vector2(point.x - _bounds.OffsetX, _bounds.OffsetY - point.y);
            return true;
        }

        public Vector2 ToCanvasPoint(Vector2 treePoint) => NodeGraphGeometry.ToCanvasPoint(treePoint, _bounds);

        public bool ContainsKey(string key) => _wrapperByKey.ContainsKey(key);

        public bool TryFindNodeKey(VisualElement pressTarget, out string key)
        {
            for (var current = pressTarget; current != null && current != _canvas; current = current.parent)
            {
                if (_keyByWrapper.TryGetValue(current, out key)) return true;
            }
            key = null;
            return false;
        }

        private static void SetPosition(VisualElement wrapper, Vector2 point)
        {
            wrapper.style.left = point.x;
            wrapper.style.top = point.y;
        }

        private void ApplyBounds(NodeGraphCanvasBounds bounds)
        {
            _bounds = bounds;
            _canvas.style.width = bounds.Width;
            _canvas.style.height = bounds.Height;
        }
    }
}
