using System;
using System.Collections.Generic;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 座標ごとに全員向けの前回値を覚え、変わった項目だけを取り出す
    // Tracks previous broadcast values per position and returns only changed items
    internal sealed class BlockStateChangeLedger
    {
        private readonly Dictionary<Vector3Int, Dictionary<string, byte[]>> _lastDetails = new();
        private readonly List<string> _missingKeys = new();

        // 全員向けの差分を使い回しのリストに入れ、台帳を今回の値で更新する
        // Put broadcast diffs in the reused list and update the ledger to the current values
        public void TakeChanges(Vector3Int pos, List<KeyValuePair<string, byte[]>> everyoneItems, List<KeyValuePair<string, byte[]>> changed)
        {
            changed.Clear();
            // silent-ok: 全員向けの項目も前回値もなければ、台帳に座標を作る必要がない
            // A position with no current or previous broadcast items needs no ledger entry
            if (everyoneItems.Count == 0 && !_lastDetails.ContainsKey(pos)) return;
            var last = GetOrCreate(pos, everyoneItems.Count);

            foreach (var detail in everyoneItems)
            {
                if (last.TryGetValue(detail.Key, out var lastBytes) && detail.Value.AsSpan().SequenceEqual(lastBytes)) continue;
                last[detail.Key] = detail.Value;
                changed.Add(detail);
            }

            ReportMissingKeys(pos, everyoneItems, last);
        }

        // 初期pullで送る全員向けの値を差分の基準にする
        // Use the broadcast items sent by the initial pull as the diff baseline
        public void RememberSent(Vector3Int pos, List<KeyValuePair<string, byte[]>> everyoneItems)
        {
            if (everyoneItems.Count == 0) return;
            var last = GetOrCreate(pos, everyoneItems.Count);
            foreach (var item in everyoneItems) last[item.Key] = item.Value;
        }

        public void Forget(Vector3Int pos)
        {
            _lastDetails.Remove(pos);
        }

        private Dictionary<string, byte[]> GetOrCreate(Vector3Int pos, int capacity)
        {
            if (_lastDetails.TryGetValue(pos, out var last)) return last;
            last = new Dictionary<string, byte[]>(capacity);
            _lastDetails[pos] = last;
            return last;
        }

        // 全員向けの項目が消えても通信で削除を伝えられないので、開発者へ知らせる
        // Report missing broadcast items to developers because the wire cannot express a removal
        private void ReportMissingKeys(Vector3Int pos, List<KeyValuePair<string, byte[]>> everyoneItems, Dictionary<string, byte[]> last)
        {
            if (last.Count == everyoneItems.Count) return;
            _missingKeys.Clear();
            foreach (var key in last.Keys)
            {
                if (!ContainsKey(everyoneItems, key)) _missingKeys.Add(key);
            }
            foreach (var key in _missingKeys)
            {
                last.Remove(key);
                Debug.LogError($"[BlockState] The block at {pos} stopped reporting state item '{key}'. Clients keep the last value because a removed item cannot be sent.");
            }

            #region Internal

            static bool ContainsKey(List<KeyValuePair<string, byte[]>> items, string key)
            {
                foreach (var item in items)
                {
                    if (item.Key == key) return true;
                }
                return false;
            }

            #endregion
        }
    }
}
