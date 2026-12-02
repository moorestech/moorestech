using System;
using System.Collections.Generic;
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
        private readonly List<(string from, string to)> _lineKeys = new();
        private readonly List<(NodeGraphEdgeLabel label, VisualElement holder)> _labels = new();
        private NodeGraphCanvasBounds _bounds;

        public NodeGraphScene(VisualElement canvas)
        {
            _canvas = canvas;
            _canvas.Add(_edgeLayer);
            _labelLayer.AddToClassList("node-graph__label-layer");
            _canvas.Add(_labelLayer);
            ApplyBounds(NodeGraphGeometry.ComputeCanvasBounds(Array.Empty<Vector2>(), NodeGraphGeometry.CanvasPadding));
        }

        public bool HasNodes => 0 < _keyByWrapper.Count;

        public void Rebuild(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> labels)
        {
            // 前の包み・ラベルを外し、重複キーを除いたノードの境界を決める
            // Remove previous wrappers and labels, then size the canvas from the de-duplicated nodes
            foreach (var wrapper in _keyByWrapper.Keys) wrapper.RemoveFromHierarchy();
            _keyByWrapper.Clear();
            _wrapperByKey.Clear();
            _pointByKey.Clear();
            _lineKeys.Clear();
            _labelLayer.Clear();
            _labels.Clear();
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
            Redraw();

            #region Internal

            void AddLines(NodeGraphNode node)
            {
                foreach (var previousKey in node.PreviousKeys)
                {
                    if (_pointByKey.ContainsKey(previousKey))
                    {
                        _lineKeys.Add((node.Key, previousKey));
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
                _labels.Add((label, holder));
            }

            void IgnorePicking(VisualElement element)
            {
                element.pickingMode = PickingMode.Ignore;
                foreach (var child in element.Children()) IgnorePicking(child);
            }

            #endregion
        }

        public void MoveNode(string key, Vector2 treePosition)
        {
            // ドラッグ中は境界を変えず、点だけ動かして線・ラベル・包みを置き直す
            // While dragging, keep the bounds and only move the point, re-placing lines, labels and the wrapper
            _pointByKey[key] = ToCanvasPoint(treePosition);
            Redraw();
        }

        public Vector2 TreePositionOf(string key)
        {
            var point = _pointByKey[key];
            return new Vector2(point.x - _bounds.OffsetX, _bounds.OffsetY - point.y);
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

        private void Redraw()
        {
            var lines = new List<NodeGraphLine>();
            foreach (var (from, to) in _lineKeys) lines.Add(NodeGraphGeometry.LineBetween(_pointByKey[from], _pointByKey[to]));
            _edgeLayer.SetLines(lines);
            foreach (var (key, wrapper) in _wrapperByKey)
            {
                wrapper.style.left = _pointByKey[key].x;
                wrapper.style.top = _pointByKey[key].y;
            }
            foreach (var (label, holder) in _labels)
            {
                var middle = (_pointByKey[label.FromKey] + _pointByKey[label.ToKey]) * 0.5f;
                holder.style.left = middle.x;
                holder.style.top = middle.y;
            }
        }

        private void ApplyBounds(NodeGraphCanvasBounds bounds)
        {
            _bounds = bounds;
            _canvas.style.width = bounds.Width;
            _canvas.style.height = bounds.Height;
        }
    }
}
