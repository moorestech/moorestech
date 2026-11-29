using System;
using System.Collections.Generic;
using Game.Block.Interface.State;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 座標ごと・項目ごとに、最後に送る対象として見た状態のバイト列を覚え、前回から変わった項目だけを取り出す
    // Remembers, per position and per item, the bytes last seen for sending, and takes out only the items changed since
    internal sealed class BlockStateChangeLedger
    {
        private readonly Dictionary<Vector3Int, Dictionary<string, byte[]>> _lastDetails = new();
        private readonly List<string> _missingKeys = new();

        // 前回から変わった項目を changed へ入れる(呼び手の使い回しのリスト。変化が無ければ空のまま)。台帳は今回の値で更新する
        // Fills changed with the items changed since the last call (the caller's reused list; it stays empty when nothing changed) and updates the ledger to the current values
        public void TakeChanges(Vector3Int pos, BlockState state, List<KeyValuePair<string, byte[]>> changed)
        {
            changed.Clear();
            var current = state.CurrentStateDetails;
            if (!_lastDetails.TryGetValue(pos, out var last))
            {
                last = new Dictionary<string, byte[]>(current.Count);
                _lastDetails[pos] = last;
            }

            foreach (var detail in current)
            {
                if (last.TryGetValue(detail.Key, out var lastBytes) && detail.Value.AsSpan().SequenceEqual(lastBytes)) continue;
                last[detail.Key] = detail.Value;
                changed.Add(detail);
            }

            ReportMissingKeys(pos, current, last);
        }

        // 全項目を「送った」として覚える(初回取得への返答用)
        // Remembers every item as sent (for the reply to the initial pull)
        public void Remember(Vector3Int pos, BlockState state)
        {
            _lastDetails[pos] = new Dictionary<string, byte[]>(state.CurrentStateDetails);
        }

        public void Forget(Vector3Int pos)
        {
            _lastDetails.Remove(pos);
        }

        // 前回あった項目が今回無いのは、ブロックの項目の集合が寿命中に変わった印。通信では「消えた」を表せないので開発者へ知らせる
        // An item present last time but absent now means the block's item set changed during its life; the wire cannot express a removal, so report it to developers
        private void ReportMissingKeys(Vector3Int pos, Dictionary<string, byte[]> current, Dictionary<string, byte[]> last)
        {
            if (last.Count == current.Count) return;
            _missingKeys.Clear();
            foreach (var key in last.Keys)
            {
                if (!current.ContainsKey(key)) _missingKeys.Add(key);
            }
            foreach (var key in _missingKeys)
            {
                last.Remove(key);
                Debug.LogError($"[BlockState] The block at {pos} stopped reporting state item '{key}'. Clients keep the last value because a removed item cannot be sent.");
            }
        }
    }
}
