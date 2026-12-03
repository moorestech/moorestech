using System;
using System.Collections.Generic;
using System.Linq;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// ノードグラフへ渡す入力（ノードの列と初回の注目点）。Web の TreeView の nodes・initialFocus
    /// Input passed to the node graph (the nodes and the initial focus); the Web TreeView nodes and initialFocus
    /// </summary>
    public sealed class NodeGraphContent
    {
        public IReadOnlyList<NodeGraphNode> Nodes { get; }
        public IReadOnlyList<NodeGraphEdgeLabel> EdgeLabels { get; }
        public NodeGraphFocus InitialFocus { get; }

        public NodeGraphContent(IReadOnlyList<NodeGraphNode> nodes, NodeGraphFocus initialFocus) : this(nodes, Array.Empty<NodeGraphEdgeLabel>(), initialFocus)
        {
        }

        public NodeGraphContent(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> edgeLabels, NodeGraphFocus initialFocus)
        {
            Nodes = nodes;
            EdgeLabels = edgeLabels;
            InitialFocus = initialFocus;
        }

        // 組み直しの要らない同じ形か（並び・キー・座標・前提・カード・注目点）。研究とチャレンジが共有する唯一の基準
        // Whether the shape needs no rebuild (order, keys, positions, prerequisites, cards, focus); the single criterion shared by research and challenges
        public bool HasSameShapeAs(NodeGraphContent other)
        {
            if (!HasSameElements(other)) return false;
            for (var i = 0; i < Nodes.Count; i++)
                if (Nodes[i].TreePosition != other.Nodes[i].TreePosition) return false;
            var hasFocus = InitialFocus.TryGetPoint(out var focus);
            return hasFocus == other.InitialFocus.TryGetPoint(out var otherFocus) && focus == otherFocus;
        }

        internal bool HasSameElements(NodeGraphContent other)
        {
            if (Nodes.Count != other.Nodes.Count) return false;
            for (var i = 0; i < Nodes.Count; i++)
            {
                if (!HasSameNode(Nodes[i], other.Nodes[i])) return false;
            }
            // 矢印のラベルも並び・両端・要素の同一性まで見る
            // Edge labels are compared by order, endpoints and element identity too
            if (EdgeLabels.Count != other.EdgeLabels.Count) return false;
            for (var i = 0; i < EdgeLabels.Count; i++)
            {
                if (!HasSameLabel(EdgeLabels[i], other.EdgeLabels[i])) return false;
            }
            return true;

            #region Internal

            bool HasSameNode(NodeGraphNode node, NodeGraphNode otherNode)
            {
                // カードの差し替えも組み直しが要るので要素の同一性まで見る
                // Swapping a card also needs a rebuild, so compare element identity too
                return node.Key == otherNode.Key && node.PreviousKeys.SequenceEqual(otherNode.PreviousKeys) && ReferenceEquals(node.Card, otherNode.Card);
            }

            bool HasSameLabel(NodeGraphEdgeLabel label, NodeGraphEdgeLabel otherLabel)
            {
                return label.FromKey == otherLabel.FromKey && label.ToKey == otherLabel.ToKey && label.AvoidOverlap == otherLabel.AvoidOverlap && ReferenceEquals(label.Label, otherLabel.Label);
            }

            #endregion
        }
    }
}
