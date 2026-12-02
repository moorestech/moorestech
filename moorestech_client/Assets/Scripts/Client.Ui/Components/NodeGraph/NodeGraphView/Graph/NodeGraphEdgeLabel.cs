using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// 線の中点に表示／押下を透過
    /// Center on the edge / Ignore pointer hits.
    /// </summary>
    public sealed class NodeGraphEdgeLabel
    {
        public string FromKey { get; }
        public string ToKey { get; }
        public VisualElement Label { get; }
        internal bool AvoidOverlap { get; }

        public NodeGraphEdgeLabel(string fromKey, string toKey, VisualElement label) : this(fromKey, toKey, label, false)
        {
        }

        public NodeGraphEdgeLabel(string fromKey, string toKey, VisualElement label, bool avoidOverlap)
        {
            FromKey = fromKey;
            ToKey = toKey;
            Label = label;
            AvoidOverlap = avoidOverlap;
        }
    }

    internal sealed class NodeGraphEdgeRoutes
    {
        private const float LabelGap = 4f;
        private readonly List<NodeGraphLine> _lines = new();
        private readonly Dictionary<string, List<Route>> _routesByNode = new();
        private readonly List<Route> _avoidingOverlap = new();
        private readonly List<Rect> _occupied = new();
        private readonly NodeGraphEdgeLayer _layer;
        private readonly IReadOnlyDictionary<string, Vector2> _points;
        private readonly IReadOnlyDictionary<string, VisualElement> _wrappers;

        public NodeGraphEdgeRoutes(NodeGraphEdgeLayer layer, IReadOnlyDictionary<string, Vector2> points, IReadOnlyDictionary<string, VisualElement> wrappers)
        {
            _layer = layer;
            _points = points;
            _wrappers = wrappers;
        }

        public void Clear()
        {
            _lines.Clear();
            _routesByNode.Clear();
            _avoidingOverlap.Clear();
        }

        public void Add(string from, string to, VisualElement label, bool avoidOverlap)
        {
            var route = new Route(from, to, label, _lines.Count);
            if (avoidOverlap)
            {
                _avoidingOverlap.Add(route);
                label.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    // 位置だけの変更では同じ配置を再計算しない
                    // A position-only geometry event does not alter collision bounds
                    if (evt.oldRect.size != evt.newRect.size) PlaceLabels();
                });
            }
            for (var i = 0; i < route.SegmentCount; i++) _lines.Add(default);
            Index(from);
            if (from != to) Index(to);
            route.Draw(_points, _lines, route.Anchor(_points));

            #region Internal

            void Index(string key)
            {
                if (!_routesByNode.TryGetValue(key, out var routes)) _routesByNode.Add(key, routes = new List<Route>());
                routes.Add(route);
            }

            #endregion
        }

        public void Publish() => _layer.SetLines(_lines);

        public void Move(string node)
        {
            if (_routesByNode.TryGetValue(node, out var routes))
                foreach (var route in routes) route.Draw(_points, _lines, route.Anchor(_points));
            PlaceLabels();
            _layer.MarkDirtyRepaint();
        }

        internal void PlaceLabels()
        {
            if (_avoidingOverlap.Count == 0) return; // silent-ok: 回避対象がない / 通常の辺は Move が描く
            _occupied.Clear();
            foreach (var pair in _wrappers)
            {
                var size = pair.Value[0].layout.size;
                if (0f < size.x && 0f < size.y) _occupied.Add(new Rect(_points[pair.Key] - size * 0.5f, size));
            }
            foreach (var route in _avoidingOverlap)
            {
                var center = route.Anchor(_points);
                var size = route.LabelSize;
                if (0f < size.x && 0f < size.y)
                {
                    var bounds = new Rect(center - size * 0.5f, size);
                    // 退避方向の順に調べると、丸め誤差で同じ障害物に戻ることがない
                    // Sweep each obstacle once in the direction in which this label moves.
                    _occupied.Sort((a, b) => route.IsLoop ? b.yMax.CompareTo(a.yMax) : a.yMin.CompareTo(b.yMin));
                    for (var i = 0; i < _occupied.Count; i++)
                    {
                        var previous = _occupied[i];
                        if (previous.xMax <= bounds.xMin || bounds.xMax <= previous.xMin ||
                            previous.yMax + LabelGap <= bounds.yMin || bounds.yMax + LabelGap <= previous.yMin) continue;

                        // 自己辺は上へ逃がして箱を一周する形を保つ
                        // Shift self-loop labels upward to keep their route around the card
                        bounds.y = route.IsLoop ? previous.yMin - size.y - LabelGap : previous.yMax + LabelGap;
                    }
                    _occupied.Add(bounds);
                    center = bounds.center;
                }
                route.Draw(_points, _lines, center);
            }
            _layer.MarkDirtyRepaint();
        }

        private sealed class Route
        {
            private readonly string _from;
            private readonly string _to;
            private readonly VisualElement _label;
            private readonly int _start;
            internal Vector2 LabelSize => _label.layout.size;
            internal bool IsLoop => _from == _to;
            internal int SegmentCount => _label == null ? 1 : IsLoop ? 4 : 2;

            internal Route(string from, string to, VisualElement label, int start)
            {
                _from = from;
                _to = to;
                _label = label;
                _start = start;
            }

            internal Vector2 Anchor(IReadOnlyDictionary<string, Vector2> points)
            {
                return _from == _to ? points[_from] + new Vector2(140f, -90f) : (points[_from] + points[_to]) * 0.5f;
            }

            internal void Draw(IReadOnlyDictionary<string, Vector2> points, List<NodeGraphLine> lines, Vector2 center)
            {
                var from = points[_from];
                var to = points[_to];
                var index = _start;
                if (_label == null)
                {
                    Segment(from, to);
                    return;
                }

                // 自己辺は箱の外を回し、他の線はそれぞれの流量ラベルを経由する
                // Draw self loops outside the card and run every other edge through its own flow label
                if (_from == _to)
                {
                    var corner = new Vector2(center.x, from.y);
                    Segment(from, corner);
                    Segment(corner, center);
                    Segment(center, new Vector2(from.x, center.y));
                    Segment(new Vector2(from.x, center.y), from);
                }
                else
                {
                    Segment(from, center);
                    Segment(center, to);
                }
                // 退避は変形で表し、寸法通知からレイアウトを再帰させない
                // Offset the label through its transform to avoid a recursive layout pass.
                var anchor = Anchor(points);
                _label.style.left = anchor.x;
                _label.style.top = anchor.y;
                var verticalShift = center.y - anchor.y;
                _label.style.translate = new Translate(Length.Percent(-50),
                    verticalShift == 0f ? Length.Percent(-50) : new Length(verticalShift - LabelSize.y * 0.5f));

                #region Internal

                void Segment(Vector2 a, Vector2 b) => lines[index++] = NodeGraphGeometry.LineBetween(a, b);

                #endregion
            }
        }
    }
}
