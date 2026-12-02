using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// 線（fromKey → toKey）の中点に置く表示。押下は拾わない
    /// Element placed at the midpoint of a line (fromKey → toKey); never picks presses
    /// </summary>
    public sealed class NodeGraphEdgeLabel
    {
        public string FromKey { get; }
        public string ToKey { get; }
        public VisualElement Label { get; }

        public NodeGraphEdgeLabel(string fromKey, string toKey, VisualElement label)
        {
            FromKey = fromKey;
            ToKey = toKey;
            Label = label;
        }
    }

    // 各搬送とラベルは同じ経路を使い、箱の移動時は両端の索引から更新する
    // Each flow and label share a route, indexed by endpoint for drag updates.
    internal sealed class NodeGraphEdgeRoutes
    {
        private readonly List<NodeGraphLine> _lines = new();
        private readonly Dictionary<string, List<Route>> _routesByNode = new();
        private readonly Dictionary<Vector2Int, int> _lanes = new();
        private readonly NodeGraphEdgeLayer _layer;

        public NodeGraphEdgeRoutes(NodeGraphEdgeLayer layer) => _layer = layer;

        public void Clear()
        {
            _lines.Clear();
            _routesByNode.Clear();
            _lanes.Clear();
        }

        public void Add(string from, string to, VisualElement label, IReadOnlyDictionary<string, Vector2> points)
        {
            var midpoint = Vector2Int.RoundToInt((points[from] + points[to]) * 0.5f);
            var lane = 0;
            if (label != null)
            {
                _lanes.TryGetValue(midpoint, out lane);
                _lanes[midpoint] = lane + 1;
            }
            var route = new Route(from, to, label, lane, _lines.Count);
            for (var i = 0; i < route.SegmentCount; i++) _lines.Add(default);
            Index(from);
            if (from != to) Index(to);
            route.Update(points, _lines);

            #region Internal

            void Index(string key)
            {
                if (!_routesByNode.TryGetValue(key, out var routes)) _routesByNode.Add(key, routes = new List<Route>());
                routes.Add(route);
            }

            #endregion
        }

        public void Publish() => _layer.SetLines(_lines);

        public void Move(string node, IReadOnlyDictionary<string, Vector2> points)
        {
            if (_routesByNode.TryGetValue(node, out var routes))
                foreach (var route in routes) route.Update(points, _lines);
            _layer.MarkDirtyRepaint();
        }

        private sealed class Route
        {
            private readonly string _from;
            private readonly string _to;
            private readonly VisualElement _label;
            private readonly int _lane;
            private readonly int _start;
            internal int SegmentCount => _label == null ? 1 : _from == _to ? 6 : 4;

            internal Route(string from, string to, VisualElement label, int lane, int start)
            {
                _from = from;
                _to = to;
                _label = label;
                _lane = lane;
                _start = start;
            }

            internal void Update(IReadOnlyDictionary<string, Vector2> points, List<NodeGraphLine> lines)
            {
                var from = points[_from];
                var to = points[_to];
                var index = _start;
                if (_label == null)
                {
                    Segment(from, to);
                    return;
                }

                Vector2 middle, direction;
                if (_from == _to)
                {
                    var corner = from + new Vector2(140f + _lane * 70f, 0f);
                    middle = corner - new Vector2(0f, 90f);
                    var top = new Vector2(from.x, middle.y);
                    Segment(from, corner);
                    Segment(corner, middle);
                    Segment(middle, top);
                    Segment(top, from);
                    direction = Vector2.left;
                }
                else
                {
                    var axis = (to - from).normalized;
                    // 同じ中点を通る線は安定した向きの法線上で分け、反対向きでも重ならないようにする
                    // Use a canonical normal so crossing and antiparallel routes have distinct badge positions.
                    var normal = new Vector2(-axis.y, axis.x);
                    if (0 > normal.y || 0 == normal.y && 0 > normal.x) normal = -normal;
                    middle = (from + to) * 0.5f + normal * (_lane * 62f);
                    Segment(from, middle);
                    Segment(middle, to);
                    direction = (to - middle).normalized;
                }
                _label.style.left = middle.x;
                _label.style.top = middle.y;
                var tip = middle + direction * 39f;
                var side = new Vector2(-direction.y, direction.x) * 6f;
                Segment(tip - direction * 10f + side, tip);
                Segment(tip - direction * 10f - side, tip);

                #region Internal

                void Segment(Vector2 a, Vector2 b) => lines[index++] = NodeGraphGeometry.LineBetween(a, b);

                #endregion
            }
        }
    }
}
