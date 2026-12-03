using Client.Game.InGame.BlockSystem.PlaceSystem.Undo.Removal;
using Client.Game.InGame.BlockSystem.StateProcessor.ConnectionLine;
using System;
using Client.Game.InGame.Block.Index;
using System.Collections.Generic;
using Client.Game.InGame.BlockSystem;
using Client.Game.InGame.BlockSystem.PlaceSystem.Util;
using Client.Game.InGame.Context;
using Client.Game.InGame.Map.NearestSearch;
using CommandForgeGenerator.Command;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using UniRx;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    public class BlockGameObjectDataStore : MonoBehaviour, ISkitBlockObjectControl, IBlockOccupancyQuery, IConnectionLineEndpointQuery
    {
        public IReadOnlyDictionary<Vector3Int, BlockGameObject> BlockGameObjectDictionary => _blockObjectsDictionary;
        private readonly Dictionary<Vector3Int, BlockGameObject> _blockObjectsDictionary = new();

        // BlockInstanceIdで検索用の辞書
        // Dictionary for searching by BlockInstanceId
        public IReadOnlyDictionary<BlockInstanceId, BlockGameObject> BlockGameObjectByInstanceIdDictionary => _blockObjectsByInstanceIdDictionary;
        private readonly Dictionary<BlockInstanceId, BlockGameObject> _blockObjectsByInstanceIdDictionary = new();
        private readonly BlockGameObjectChunkRoots _chunkRoots = new();

        public IObservable<BlockGameObject> OnBlockPlaced => _onBlockPlaced;
        private readonly Subject<BlockGameObject> _onBlockPlaced = new();
        public IObservable<Vector3Int> OnBlockRemoved => _onBlockRemoved;
        private readonly Subject<Vector3Int> _onBlockRemoved = new();
        public ulong OccupancyRevision { get; private set; }
        // ブロック種別ごとの索引。種別での列挙に全ブロック走査を使わないため
        // Per-block-type index, so enumerating one type needs no full scan
        private readonly BlockTypeIndex _blockTypeIndex = new();

        // 占有セルからブロックを引く索引。設置照準がセルをたどるのに使う
        // Occupied-cell index that placement aim traverses
        public BlockOccupiedCellIndex OccupiedCells { get; private set; } = new();

        // ブロックGUID別の最近傍索引。全ブロック走査での最寄り探索を毎フレーム回さないため（前例: OutcropGameObjectDatastore）
        // Per-block-GUID nearest index, so no per-frame full scan is needed for nearest lookups (precedent: OutcropGameObjectDatastore)
        private readonly NearestTargetIndex<BlockGameObject> _nearestIndex = new();

        public BlockGameObject GetBlockGameObject(Vector3Int position) => _blockObjectsDictionary.GetValueOrDefault(position);
        public bool ContainsBlockGameObject(Vector3Int position) => _blockObjectsDictionary.ContainsKey(position);
        public bool TryGetBlockGameObject(Vector3Int position, out BlockGameObject blockGameObject) => _blockObjectsDictionary.TryGetValue(position, out blockGameObject);
        public bool TryGetBlockGameObject(BlockInstanceId blockInstanceId, out BlockGameObject blockGameObject) => _blockObjectsByInstanceIdDictionary.TryGetValue(blockInstanceId, out blockGameObject);

        public bool TryGetPosition(BlockInstanceId instanceId, out Vector3Int position)
        {
            position = default;
            if (!_blockObjectsByInstanceIdDictionary.TryGetValue(instanceId, out var block)) return false;
            position = block.BlockPosInfo.OriginalPos;
            return true;
        }

        /// <summary>
        ///     指定GUIDのブロックのうち、その座標から最も近いものを返す。1つも無ければnull
        ///     Returns the block of that GUID nearest to the position, or null when there is none
        /// </summary>
        public BlockGameObject SearchNearestBlock(Guid blockGuid, Vector3 position)
        {
            return _nearestIndex.TrySearchNearest(blockGuid, position, out var block, out _) ? block : null;
        }

        // 照準はモードを問わず常にこの索引をたどる（ADR 0100 決定6）
        // The aim always traverses this index regardless of mode (ADR 0100 decision 6)
        private void Awake()
        {
            PlacementAimTargetCells.Enable(OccupiedCells);
        }

        // シーン破棄で照準が古い索引を持ち続けないよう、自分の索引なら外す
        // Release the aim target on scene destruction when it is this store's index
        private void OnDestroy()
        {
            if (PlacementAimTargetCells.Current == OccupiedCells) PlacementAimTargetCells.Disable();
        }

        public void SetActive(bool active)
        {
            gameObject.SetActive(active);
            _chunkRoots.SetActive(active);
        }
        public void PlaceBlock(Vector3Int blockPosition, BlockId blockId, BlockDirection blockDirection, BlockInstanceId blockInstanceId, bool playPlaceAnimation)
        {
            // すでにブロックがあり、IDが違う場合は新しいブロックに置き換えるために削除する
            // If a block already exists and the ID is different, delete it to replace with a new block
            if (_blockObjectsDictionary.ContainsKey(blockPosition))
            {
                // IDが同じ時は再設置の必要がないため処理を終了
                // If the ID is the same, no need to re-place, so exit
                if (_blockObjectsDictionary[blockPosition].BlockId == blockId)
                {
                    return;
                }

                // IDが違うため削除（BlockInstanceId辞書からも削除）
                // Delete because the ID is different (also remove from BlockInstanceId dictionary)
                var oldBlock = _blockObjectsDictionary[blockPosition];
                ForgetFromIndexes(oldBlock);
                Destroy(oldBlock.gameObject);
                _blockObjectsDictionary.Remove(blockPosition);
            }
            // 新しいブロックを設置
            // Place a new block
            var pos = SlopeBlockPlaceSystem.GetBlockPositionToPlacePosition(blockPosition, blockDirection, blockId);
            var rot = blockDirection.GetRotation();

            var block = ClientContext.BlockGameObjectPrefabContainer.CreateBlock(blockId, pos, rot, _chunkRoots.GetRoot(blockPosition), blockPosition, blockDirection, blockInstanceId);
            if (playPlaceAnimation)
            {
                // 単発の配置イベントだけ設置アニメーションを再生する
                // Play place animation only for single placement events
                block.PlayPlaceAnimation().Forget();
            }
            
            _blockObjectsDictionary.Add(blockPosition, block);
            _blockObjectsByInstanceIdDictionary.Add(blockInstanceId, block);
            _nearestIndex.Register(block.BlockMasterElement.BlockGuid, block);
            _blockTypeIndex.Register(block);
            OccupiedCells.Register(block.BlockPosInfo);
            OccupancyRevision++;
            _onBlockPlaced.OnNext(block);
        }
        
        public void RemoveBlock(Vector3Int blockPosition)
        {
            // すでにブロックが置かれている時のみブロックを削除する
            // Only delete the block if it already exists
            if (!_blockObjectsDictionary.ContainsKey(blockPosition)) return;

            var block = _blockObjectsDictionary[blockPosition];
            block.DestroyBlock().Forget();
            ForgetFromIndexes(block);
            _blockObjectsDictionary.Remove(blockPosition);
            OccupancyRevision++;
            
            // ブロック削除イベントを発行
            // Fire block removal event
            _onBlockRemoved.OnNext(blockPosition);
        }
        
        // 辞書から消すのと同じ瞬間に全索引から外す。破棄アニメ中は設置照準にも当たらない
        // Drop from every index the moment it leaves the dictionary, so a destroy animation is not hit by placement aim
        private void ForgetFromIndexes(BlockGameObject block)
        {
            _blockObjectsByInstanceIdDictionary.Remove(block.BlockInstanceId);
            DropFromNearestIndex(block);
            _blockTypeIndex.Remove(block);
            OccupiedCells.Remove(block.BlockPosInfo);
        }

        // 索引は墓標で外す。破棄アニメ中も探索対象へ戻らないよう、辞書から消すのと同じ瞬間に立てる
        // The index drops it as a tombstone, raised the moment it leaves the dictionary so a destroy animation never keeps it searchable
        private void DropFromNearestIndex(BlockGameObject block)
        {
            block.MarkUnsearchable();
            _nearestIndex.NotifyTargetUnsearchable(block.BlockMasterElement.BlockGuid);
        }

        public IReadOnlyList<BlockGameObject> GetBlocksByBlockType(string blockType)
        {
            return _blockTypeIndex.GetBlocks(blockType);
        }

        public bool IsOverlapPositionInfo(BlockPositionInfo target)
        {
            // 設置プレビューから毎フレーム呼ばれるため、全ブロック走査でなく占有セル索引で対象範囲のセルだけ引く
            // Called every frame by the placement preview, so look up only the target cells in the occupied-cell index instead of scanning all blocks
            return OccupiedCells.IsAnyCellOccupied(target);
        }

        public BlockFootprintOccupancy GetOccupancy(Vector3Int origin, BlockDirection direction, BlockId blockId)
        {
            // IDから占有範囲を一箇所で構築する
            // Build the footprint from the block id in one place
            var size = MasterHolder.BlockMaster.GetBlockMaster(blockId).BlockSize;
            var target = new BlockPositionInfo(origin, direction, size);
            // 同じブロックが残っていても他ブロックとの重なりを優先する
            // Another overlapping block takes priority even when the original remains
            var sameBlockPresent = false;
            foreach (var block in _blockObjectsDictionary.Values)
            {
                if (!block.BlockPosInfo.IsOverlap(target)) continue;
                if (block.BlockPosInfo.OriginalPos == target.OriginalPos && block.BlockId == blockId)
                {
                    sameBlockPresent = true;
                    continue;
                }
                return BlockFootprintOccupancy.OtherBlock;
            }
            return sameBlockPresent ? BlockFootprintOccupancy.SameBlockPresent : BlockFootprintOccupancy.Free;
        }
    }
}
