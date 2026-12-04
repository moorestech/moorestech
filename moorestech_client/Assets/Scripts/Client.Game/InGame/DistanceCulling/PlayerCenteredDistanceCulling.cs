using System;
using Unity.Profiling;
using Client.Game.InGame.Player;
using UnityEngine;

namespace Client.Game.InGame.DistanceCulling
{
    /// <summary>
    /// - 一定距離の移動で再評価
    /// - チャンクの半径内外差分を反映
    /// - Reevaluate after a set movement distance
    /// - Apply the chunk range-membership delta
    /// </summary>
    public sealed class PlayerCenteredDistanceCulling
    {
        private readonly PlayerSystemContainer _playerSystemContainer;
        private readonly DistanceCullingChunkTable _chunkTable;
        private readonly float _radius;
        private readonly float _reevalMoveDistance;
        // 用途ごとの再評価コストをProfilerで見分ける
        // Tells each use's re-evaluation cost apart in the Profiler
        private readonly ProfilerMarker _reevaluateMarker;

        private Vector3 _lastEvalPosition;
        private bool _hasEvaluated;

        internal PlayerCenteredDistanceCulling(string profilerName, PlayerSystemContainer playerSystemContainer, float chunkSize, float radius, float reevalMoveDistance)
        {
            _reevaluateMarker = new ProfilerMarker($"DistanceCulling.{profilerName}");
            _playerSystemContainer = playerSystemContainer;
            _chunkTable = new DistanceCullingChunkTable(chunkSize);
            _radius = radius;
            _reevalMoveDistance = reevalMoveDistance;
        }

        internal IDisposable Register(Bounds worldBounds, IDistanceCullingTarget target)
        {
            return _chunkTable.Add(worldBounds, target);
        }

        internal void Tick()
        {
            var player = _playerSystemContainer.PlayerObjectController;
            if (player == null) return; // silent-ok: プレイヤー生成前の数フレームだけ / 生成後のTickで評価が走り録画テストで確認

            var center = player.Position;
            // silent-ok: 移動閾値以内は直前の評価を維持 / 閾値を超えたTickで再評価される
            // Keep the previous evaluation until movement exceeds the threshold
            if (_hasEvaluated && (center - _lastEvalPosition).sqrMagnitude <= _reevalMoveDistance * _reevalMoveDistance) return;
            _hasEvaluated = true;
            _lastEvalPosition = center;

            using (_reevaluateMarker.Auto()) _chunkTable.UpdateForCenter(center, _radius);
        }
    }
}
