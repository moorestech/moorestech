using System.Collections.Generic;
using Game.Block.Interface;
using UnityEngine;

namespace Client.Game.InGame.Block.Index
{
    public sealed class BlockOccupiedCellIndex
    {
        private readonly Dictionary<Vector3Int, BlockPositionInfo> _blockByCell = new();
        private bool _hasBounds;
        private Vector3Int _minCell;
        private Vector3Int _maxCell;

        // 照準の走査が空の区画を飛ばすための八分木。ビットが立つセルと辞書にあるセルは常に一致させる
        // Octree the aim walk uses to skip empty regions; its set bits always match the cells in the dictionary
        internal OccupiedCellOctree Octree { get; private set; } = new();

        public void Register(BlockPositionInfo posInfo)
        {
            // 外接直方体は広げるだけで縮めない。木の拡張が例外で止まっても入ったセルが範囲外にならないよう、セルより先に広げる
            // The bounding box only grows; widen it before the cells so cells already added stay inside even if the octree growth throws
            var min = posInfo.MinPos;
            var max = posInfo.MaxPos;
            _minCell = _hasBounds ? Vector3Int.Min(_minCell, min) : min;
            _maxCell = _hasBounds ? Vector3Int.Max(_maxCell, max) : max;
            _hasBounds = true;

            // 占有する全セルをこのブロックに結ぶ
            // Bind every occupied cell to this block
            for (var x = min.x; x <= max.x; x++)
            for (var y = min.y; y <= max.y; y++)
            for (var z = min.z; z <= max.z; z++)
            {
                var cell = new Vector3Int(x, y, z);
                if (!_blockByCell.ContainsKey(cell)) Octree.Add(cell);
                _blockByCell[cell] = posInfo;
            }
        }

        public void Remove(BlockPositionInfo posInfo)
        {
            // 同じ参照に結ばれたセルだけを外し、後から置かれた別ブロックを消さない
            // Clear only cells bound to this exact reference so a later block is kept
            var min = posInfo.MinPos;
            var max = posInfo.MaxPos;
            for (var x = min.x; x <= max.x; x++)
            for (var y = min.y; y <= max.y; y++)
            for (var z = min.z; z <= max.z; z++)
            {
                var cell = new Vector3Int(x, y, z);
                if (!_blockByCell.TryGetValue(cell, out var owner) || !ReferenceEquals(owner, posInfo)) continue;
                _blockByCell.Remove(cell);
                Octree.Remove(cell);
            }
        }

        public bool TryGetBlockAt(Vector3Int cell, out BlockPositionInfo posInfo)
        {
            return _blockByCell.TryGetValue(cell, out posInfo);
        }

        public bool IsAnyCellOccupied(BlockPositionInfo target)
        {
            // 対象の外接範囲のセルのうち1つでも埋まっていれば重なりとする
            // Overlap when any cell inside the target's bounds is occupied
            var min = target.MinPos;
            var max = target.MaxPos;
            for (var x = min.x; x <= max.x; x++)
            for (var y = min.y; y <= max.y; y++)
            for (var z = min.z; z <= max.z; z++)
                if (_blockByCell.ContainsKey(new Vector3Int(x, y, z))) return true;
            return false;
        }

        public bool TryGetBounds(out Vector3Int minCell, out Vector3Int maxCell)
        {
            minCell = _minCell;
            maxCell = _maxCell;
            return _hasBounds;
        }
    }
}
