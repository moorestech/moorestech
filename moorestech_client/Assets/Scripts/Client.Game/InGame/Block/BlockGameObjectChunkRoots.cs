using System.Collections.Generic;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    /// <summary>
    /// ブロックの親を水平32m区画ごとの別ルートに分ける。全ブロックを1つの親に入れると階層が50万超の1塊になり、生成・破棄・有効化のたびに塊全体の作り直しで数百msから数秒止まるため
    /// Splits block parents into separate roots per 32m horizontal chunk; one parent for all blocks makes a 500k+ hierarchy whose rebuild on every instantiate, destroy or activation stalls for hundreds of ms to seconds
    /// </summary>
    public sealed class BlockGameObjectChunkRoots
    {
        private const int ChunkSize = 32;

        private readonly Dictionary<Vector2Int, Transform> _roots = new();
        private bool _isActive = true;

        public Transform GetRoot(Vector3Int blockPosition)
        {
            var key = new Vector2Int(Mathf.FloorToInt(blockPosition.x / (float)ChunkSize), Mathf.FloorToInt(blockPosition.z / (float)ChunkSize));
            if (_roots.TryGetValue(key, out var root)) return root;

            // 新しい区画も現在の表示状態で作る
            // A new chunk root starts in the current visibility state
            var rootObject = new GameObject($"BlockGameObjects_{key.x}_{key.y}");
            rootObject.SetActive(_isActive);
            _roots.Add(key, rootObject.transform);
            return rootObject.transform;
        }

        public void SetActive(bool active)
        {
            _isActive = active;
            foreach (var root in _roots.Values) root.gameObject.SetActive(active);
        }
    }
}
