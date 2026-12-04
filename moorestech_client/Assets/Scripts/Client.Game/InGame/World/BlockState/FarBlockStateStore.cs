using System;
using System.Collections.Generic;
using UnityEngine;

namespace Client.Game.InGame.World.BlockState
{
    /// <summary>
    /// 遠いブロックの最新状態のバイト列だけを座標ごとに持つ。バッファは座標ごとに使い回し、定常では新しく確保しない
    /// Holds only the latest state bytes of far blocks per position; buffers are reused per position so steady state allocates nothing
    /// </summary>
    public class FarBlockStateStore
    {
        private sealed class PendingState
        {
            public byte[] Buffer = Array.Empty<byte>();
            public int Length;
        }

        private readonly Dictionary<Vector3Int, PendingState> _pendingByPosition = new();
        private readonly List<Vector3Int> _flushBuffer = new();

        public void Store(Vector3Int position, byte[] payload, int offset, int length)
        {
            if (!_pendingByPosition.TryGetValue(position, out var pending))
            {
                pending = new PendingState();
                _pendingByPosition.Add(position, pending);
            }
            if (pending.Buffer.Length < length) pending.Buffer = new byte[length];
            Buffer.BlockCopy(payload, offset, pending.Buffer, 0, length);
            pending.Length = length;
        }

        public void Forget(Vector3Int position)
        {
            _pendingByPosition.Remove(position);
        }

        // 中心から半径内に入った座標を取り出して渡し、持つのをやめる
        // Hands over the positions now within the radius of the center and stops holding them
        public void TakeWithin(Vector3 center, float radius, List<(Vector3Int Position, ReadOnlyMemory<byte> Bytes)> result)
        {
            result.Clear();
            _flushBuffer.Clear();
            var radiusSqr = radius * radius;
            foreach (var (position, pending) in _pendingByPosition)
            {
                if ((position - center).sqrMagnitude > radiusSqr) continue;
                result.Add((position, new ReadOnlyMemory<byte>(pending.Buffer, 0, pending.Length)));
                _flushBuffer.Add(position);
            }
            foreach (var position in _flushBuffer) _pendingByPosition.Remove(position);
        }
    }
}
