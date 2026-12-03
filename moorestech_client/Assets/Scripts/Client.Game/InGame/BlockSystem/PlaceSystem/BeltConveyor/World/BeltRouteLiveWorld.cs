using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.PlaceSystem.BeltConveyor.Route;
using Client.Game.InGame.BlockSystem.PlaceSystem.Ground;
using Game.Block.Interface;
using UniRx;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.BeltConveyor.World
{
    /// <summary>
    ///     本番の世界。占有・辺は設置と撤去の通知で1件ずつ更新し、地形は列ごとに初回のみ測定
    ///     Live world: occupancy and edges update one block per place/remove notice; terrain probed once per column
    ///     箱を持たないので範囲の上限が無い（ADR 0100）
    ///     There is no box, so there is no range limit (ADR 0100)
    /// </summary>
    public sealed class BeltRouteLiveWorld : IBeltRouteWorld
    {
        private const float NoGround = float.MinValue;

        private readonly Dictionary<Vector2Int, float> _groundMaxHeights = new();
        private readonly Dictionary<Vector3Int, int> _blockCellCounts = new();
        private readonly Dictionary<Vector3Int, int> _slopeHeadCounts = new();
        private readonly Dictionary<Vector3Int, int> _outputFaceBits = new();
        private readonly Dictionary<Vector3Int, int> _inputFaceBits = new();
        private readonly Dictionary<(Vector3Int Cell, int Bit), int> _outputBitCounts = new();
        private readonly Dictionary<(Vector3Int Cell, int Bit), int> _inputBitCounts = new();
        private readonly Dictionary<Vector3Int, BeltRouteBlockContribution> _contributionByOrigin = new();

        public BeltRouteLiveWorld(BlockGameObjectDataStore blocks)
        {
            foreach (var block in blocks.BlockGameObjectDictionary.Values) AddBlock(block);
            // 設置・撤去の通知で1件ずつ足し引きし、全ブロックの作り直しはしない（全走査は1回100ms超の止まりだった）
            // Add/remove one block per place/remove notice, never rebuilding from every block (a full scan stalled over 100ms)
            blocks.OnBlockPlaced.Subscribe(AddBlock);
            blocks.OnBlockRemoved.Subscribe(RemoveBlock);
        }

        private void AddBlock(BlockGameObject block)
        {
            // 同じ原点の別IDへの置き換えは撤去通知が無いため、先に古い分を下ろす
            // Replacing with another ID at the same origin sends no removal notice, so lower the old contribution first
            var origin = block.BlockPosInfo.OriginalPos;
            RemoveBlock(origin);

            var contribution = new BeltRouteBlockContribution();
            var min = block.BlockPosInfo.MinPos;
            var max = block.BlockPosInfo.MaxPos;
            for (var x = min.x; x <= max.x; x++)
            for (var y = min.y; y <= max.y; y++)
            for (var z = min.z; z <= max.z; z++)
                contribution.Cells.Add(new Vector3Int(x, y, z));
            BeltRouteBlockEdgeScanner.Write(block, contribution);

            foreach (var cell in contribution.Cells) ChangeCount(_blockCellCounts, cell, 1);
            foreach (var head in contribution.SlopeHeads) ChangeCount(_slopeHeadCounts, head, 1);
            foreach (var raised in contribution.OutputBits) ChangeBitCount(_outputBitCounts, _outputFaceBits, raised, 1);
            foreach (var raised in contribution.InputBits) ChangeBitCount(_inputBitCounts, _inputFaceBits, raised, 1);
            _contributionByOrigin[origin] = contribution;
        }

        private void RemoveBlock(Vector3Int origin)
        {
            if (!_contributionByOrigin.Remove(origin, out var contribution)) return;
            foreach (var cell in contribution.Cells) ChangeCount(_blockCellCounts, cell, -1);
            foreach (var head in contribution.SlopeHeads) ChangeCount(_slopeHeadCounts, head, -1);
            foreach (var raised in contribution.OutputBits) ChangeBitCount(_outputBitCounts, _outputFaceBits, raised, -1);
            foreach (var raised in contribution.InputBits) ChangeBitCount(_inputBitCounts, _inputFaceBits, raised, -1);
        }

        // 重なりがあっても撤去で他のブロックの分まで消さないよう、書いたブロックの数で持つ
        // Held as a count of writing blocks so a removal never erases another block's share
        private static void ChangeCount(Dictionary<Vector3Int, int> counts, Vector3Int cell, int delta)
        {
            var count = counts.GetValueOrDefault(cell) + delta;
            if (count == 0) counts.Remove(cell);
            else counts[cell] = count;
        }

        // 面ビットは書いたブロックの数を数え、0になった時だけ下ろす
        // Each face bit counts the blocks that raised it and is lowered only when the count reaches zero
        private static void ChangeBitCount(Dictionary<(Vector3Int Cell, int Bit), int> counts, Dictionary<Vector3Int, int> faceBits, (Vector3Int Cell, int Bit) raised, int delta)
        {
            var count = counts.GetValueOrDefault(raised) + delta;
            if (count == 0) counts.Remove(raised);
            else counts[raised] = count;

            faceBits.TryGetValue(raised.Cell, out var bits);
            bits = count > 0 ? bits | raised.Bit : bits & ~raised.Bit;
            if (bits == 0) faceBits.Remove(raised.Cell);
            else faceBits[raised.Cell] = bits;
        }

        // 埋まり判定は通常設置と同じPlacementTerrainSinkQueryへ委譲
        // Buried check delegates to PlacementTerrainSinkQuery, as normal placement
        public bool IsBlockedByTerrain(Vector3Int cell)
        {
            var groundMax = GroundMaxOf(cell.x, cell.z);
            return groundMax != NoGround && PlacementTerrainSinkQuery.IsSunkAbove(cell.y, groundMax);

            #region Internal

            // 初めて触れた列だけ地形を測る
            // Probes terrain only on a column's first touch
            float GroundMaxOf(int x, int z)
            {
                var column = new Vector2Int(x, z);
                if (_groundMaxHeights.TryGetValue(column, out var cached)) return cached;
                // silent-ok: 地表が無い列は下限なし（ADR 0081と同じ扱い）/ プレビューでそのセルが埋まらないことが見える
                // silent-ok: a column with no ground has no floor (the same treatment as ADR 0081); the preview shows that cell stays unburied
                var max = GroundHeightProbe.TryGetFootprintMaxGroundHeight(new Vector3Int(x, 0, z), BlockDirection.North, Vector3Int.one, out var probed) ? probed : NoGround;
                _groundMaxHeights[column] = max;
                return max;
            }

            #endregion
        }

        public bool IsBlockedByBlock(Vector3Int cell) => _blockCellCounts.ContainsKey(cell);
        public bool IsSlopeHead(Vector3Int cell) => _slopeHeadCounts.ContainsKey(cell);
        public int OutputFaceBits(Vector3Int cell) => _outputFaceBits.TryGetValue(cell, out var bits) ? bits : 0;
        public int InputFaceBits(Vector3Int cell) => _inputFaceBits.TryGetValue(cell, out var bits) ? bits : 0;
    }
}
