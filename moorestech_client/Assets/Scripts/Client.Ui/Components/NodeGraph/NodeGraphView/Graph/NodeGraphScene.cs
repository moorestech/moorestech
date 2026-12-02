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
            _routes = new NodeGraphEdgeRoutes(_edgeLayer, _pointByKey, _wrapperByKey);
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
            // 旧表示を除き、一意な箱で境界を計算
            // Clear old visuals and size the canvas from unique nodes.
            foreach (var wrapper in _keyByWrapper.Keys)
            {
                wrapper[0].UnregisterCallback<GeometryChangedEvent>(OnCardGeometryChanged);
                wrapper.RemoveFromHierarchy();
            }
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

            foreach (var node in placed) _pointByKey[node.Key] = ToCanvasPoint(node.TreePosition);
            foreach (var node in placed) AddLines(node);
            var avoidCards = labels.Any(label => label.AvoidOverlap);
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
                        if (!labeled.Contains((previousKey, node.Key))) _routes.Add(node.Key, previousKey, null, false);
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
                if (avoidCards) node.Card.RegisterCallback<GeometryChangedEvent>(OnCardGeometryChanged);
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
                _routes.Add(label.FromKey, label.ToKey, holder, label.AvoidOverlap);
            }

            void IgnorePicking(VisualElement element)
            {
                element.pickingMode = PickingMode.Ignore;
                foreach (var child in element.Children()) IgnorePicking(child);
            }

            #endregion
        }

        private void OnCardGeometryChanged(GeometryChangedEvent evt)
        {
            if (evt.oldRect.size != evt.newRect.size) _routes.PlaceLabels();
        }

        public bool TryMoveNode(string key, Vector2 treePosition)
        {
            if (!_wrapperByKey.TryGetValue(key, out var wrapper)) return false;
            var point = ToCanvasPoint(treePosition);
            _pointByKey[key] = point;
            SetPosition(wrapper, point);
            _routes.Move(key);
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
