using System;
using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor.ElectricWire;
using Game.Block.Interface;
using UniRx;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Common.ElectricWireAutoConnect
{
    /// <summary>
    /// 電線を持つ受信ブロックを水平16m区画で引ける索引。設置プレビューはカーソルが新しいセルへ動くたびに近傍を引くため、全2.5万ブロックの走査をブロック配置の変化時だけに減らす
    /// Index of received wire-capable blocks by 16m horizontal cell; the build preview queries neighbors on every new cursor cell, so the full 25k-block scan happens only when placement changes
    /// </summary>
    public static class ElectricWireBlockGrid
    {
        private const int CellSize = 16;

        private static readonly Dictionary<Vector2Int, List<(BlockGameObject Block, ElectricWireStateChangeProcessor Processor)>> Cells = new();
        private static readonly Dictionary<Vector3Int, Vector2Int> CellByOrigin = new();
        private static BlockGameObjectDataStore _trackedStore;
        private static IDisposable _placedSubscription;
        private static IDisposable _removedSubscription;
        // 区画は最小座標で決めるため、最大の占有幅ぶん問い合わせを広げて大きなブロックの取りこぼしを防ぐ（縮めない）
        // Cells are keyed by the min corner, so queries widen by the largest footprint to never miss big blocks (never shrinks)
        private static int _maxFootprint;

        // 自分の占有範囲を水平・高さの幅で広げた箱に掛かりうるブロックを集める。箱の厳密判定は呼び手が行う
        // Collects blocks that may touch our footprint grown by the horizontal/height widths; the caller does the exact box test
        public static void CollectNear(BlockGameObjectDataStore store, BlockPositionInfo ownInfo, int horizontal, List<(BlockGameObject Block, ElectricWireStateChangeProcessor Processor)> result)
        {
            if (_trackedStore != store) Track(store);
            result.Clear();
            var min = ToCell(ownInfo.MinPos.x - horizontal - _maxFootprint, ownInfo.MinPos.z - horizontal - _maxFootprint);
            var max = ToCell(ownInfo.MaxPos.x + horizontal, ownInfo.MaxPos.z + horizontal);
            for (var x = min.x; x <= max.x; x++)
            for (var z = min.y; z <= max.y; z++)
            {
                if (!Cells.TryGetValue(new Vector2Int(x, z), out var list)) continue;
                result.AddRange(list);
            }
        }

        // 既存ブロックを一度だけ索引に入れ、以後は設置・撤去の通知で1件ずつ足し引きする（設置のたびの全件作り直しは100ms超の止まりになっていた）
        // Index existing blocks once, then add/remove one at a time from place/remove notices (a full rebuild per placement stalled for over 100ms)
        public static void Track(BlockGameObjectDataStore store)
        {
            _placedSubscription?.Dispose();
            _removedSubscription?.Dispose();
            _trackedStore = store;
            Cells.Clear();
            CellByOrigin.Clear();
            _maxFootprint = 0;

            foreach (var block in store.BlockGameObjectByInstanceIdDictionary.Values) Add(block);
            _placedSubscription = store.OnBlockPlaced.Subscribe(Add);
            _removedSubscription = store.OnBlockRemoved.Subscribe(Remove);
        }

        private static void Add(BlockGameObject block)
        {
            // 同じ座標の別IDへの置き換えは撤去通知が無いため、先に古い登録を外す
            // Replacing with another ID at the same origin sends no removal notice, so drop the old entry first
            var info = block.BlockPosInfo;
            Remove(info.OriginalPos);
            // silent-ok: 電線を持たないブロックは接続候補にならない / 対象外なのが正しい状態
            if (!block.TryGetComponent<ElectricWireStateChangeProcessor>(out var processor)) return;

            var key = ToCell(info.MinPos.x, info.MinPos.z);
            if (!Cells.TryGetValue(key, out var list))
            {
                list = new List<(BlockGameObject, ElectricWireStateChangeProcessor)>();
                Cells.Add(key, list);
            }
            list.Add((block, processor));
            CellByOrigin[info.OriginalPos] = key;
            _maxFootprint = Mathf.Max(_maxFootprint, info.MaxPos.x - info.MinPos.x + 1, info.MaxPos.z - info.MinPos.z + 1);
        }

        private static void Remove(Vector3Int origin)
        {
            if (!CellByOrigin.Remove(origin, out var key)) return;
            Cells[key].RemoveAll(entry => entry.Block.BlockPosInfo.OriginalPos == origin);
        }

        private static Vector2Int ToCell(int x, int z)
        {
            return new Vector2Int(Mathf.FloorToInt(x / (float)CellSize), Mathf.FloorToInt(z / (float)CellSize));
        }
    }
}
