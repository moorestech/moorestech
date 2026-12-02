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
}
