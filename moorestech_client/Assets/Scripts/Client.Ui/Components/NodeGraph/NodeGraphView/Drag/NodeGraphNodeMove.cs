using UnityEngine;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// ドラッグで動かした箱の行き先（ツリー座標・Y 上向き）
    /// Destination of a dragged node (tree coordinates, Y up)
    /// </summary>
    public readonly struct NodeGraphNodeMove
    {
        public string Key { get; }
        public Vector2 TreePosition { get; }

        internal NodeGraphNodeMove(string key, Vector2 treePosition)
        {
            Key = key;
            TreePosition = treePosition;
        }
    }
}
