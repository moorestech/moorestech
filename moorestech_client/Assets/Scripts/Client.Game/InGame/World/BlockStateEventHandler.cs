using System;
using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Game.InGame.Context;
using Client.Game.InGame.Player;
using Client.Game.InGame.World.BlockState;
using MessagePack;
using Server.Event.EventReceive;
using UniRx;
using UnityEngine;
using VContainer.Unity;

namespace Client.Game.InGame.World
{
    /// <summary>
    ///     tick末尾の状態の束を座標でブロックへ振り分ける
    ///     Reads the tick-end block-state bundle once and routes each entry to its block by position (ADR 0091)
    ///     見た目だけの種類で出来た遠いブロックの状態は復号せず最新のバイト列だけを持ち、プレイヤーが近づいた時に当てる
    ///     Far blocks' display-only states are not decoded; only the latest bytes are kept and applied when the player comes near
    /// </summary>
    public class BlockStateEventHandler : IInitializable, ITickable
    {
        // 描画の距離カリング(64m)より外側から後回しにし、8m動くごとに近づいた分を当てる。描画に入る前に必ず最新が当たる
        // Defer beyond the render culling distance (64m) and apply what came near every 8m of movement, so the latest state lands before rendering
        private const float ApplyRadius = 80f;
        private const float FlushMoveDistance = 8f;

        private readonly BlockGameObjectDataStore _blockGameObjectDataStore;
        private readonly PlayerSystemContainer _playerSystemContainer;
        private readonly FarBlockStateStore _farStates = new();
        private readonly List<BlockStateBundleEntry> _entries = new();
        private readonly List<(Vector3Int Position, ReadOnlyMemory<byte> Bytes)> _nearStates = new();
        private Vector3 _lastFlushCenter;
        private bool _hasFlushed;

        public BlockStateEventHandler(BlockGameObjectDataStore blockGameObjectDataStore, PlayerSystemContainer playerSystemContainer)
        {
            _blockGameObjectDataStore = blockGameObjectDataStore;
            _playerSystemContainer = playerSystemContainer;

            // WorldDataHandlerと同じくctorで購読する。InitializeDispatchまでの受信はVanillaApiEventがバッファする
            // Subscribe in the ctor like WorldDataHandler; VanillaApiEvent buffers anything received before InitializeDispatch
            ClientContext.VanillaApi.Event.SubscribeEventResponse(ChangeBlockStateEventPacket.EventTag, OnBlockStatesTickBundle);

            // 撤去・置き換えの後に古い状態を新しいブロックへ当てない。新しいブロックは自分で状態を取り寄せる
            // Never apply an old state to a block placed later; a new block requests its own state
            blockGameObjectDataStore.OnBlockRemoved.Subscribe(_farStates.Forget);
            blockGameObjectDataStore.OnBlockPlaced.Subscribe(block => _farStates.Forget(block.BlockPosInfo.OriginalPos));
        }

        public void Initialize()
        {
        }

        public void Tick()
        {
            // silent-ok: プレイヤー生成前は後回し分を持ち越すだけ / 生成後のTickで当たる
            if (!TryGetPlayerPosition(out var center)) return;
            // silent-ok: 移動が閾値以内なら前回の当て込みで足りる / 閾値を超えたTickで当たる
            if (_hasFlushed && (center - _lastFlushCenter).sqrMagnitude <= FlushMoveDistance * FlushMoveDistance) return;
            _hasFlushed = true;
            _lastFlushCenter = center;

            _farStates.TakeWithin(center, ApplyRadius, _nearStates);
            foreach (var (position, bytes) in _nearStates) Apply(position, bytes);
        }

        private void OnBlockStatesTickBundle(byte[] payload)
        {
            using (BlockStateProfilerMarkers.DeserializeBlockState.Auto()) BlockStateBundleReader.Read(payload, _entries);
            var hasPlayer = TryGetPlayerPosition(out var center);

            // 束は発生順。近い件は途中の状態も順に当てて状態の遷移を処理側へ届け、遠い件は最新だけを持つ
            // The bundle is in occurrence order; near entries apply each intermediate state in turn, far ones keep only the latest
            foreach (var entry in _entries)
            {
                var isFar = hasPlayer && entry.IsDeferrable && (entry.Position - center).sqrMagnitude > ApplyRadius * ApplyRadius;
                if (isFar) _farStates.Store(entry.Position, payload, entry.Offset, entry.Length);
                else Apply(entry.Position, new ReadOnlyMemory<byte>(payload, entry.Offset, entry.Length));
            }
        }

        private void Apply(Vector3Int position, ReadOnlyMemory<byte> stateBytes)
        {
            // 座標にブロックが無い件は読み飛ばす
            // Skip entries whose position has no block, e.g. right after removal
            if (!_blockGameObjectDataStore.TryGetBlockGameObject(position, out var block))
            {
                Debug.Log($"[BlockStateEventHandler] 座標{position}にブロックが無いため状態を読み飛ばしました");
                return;
            }
            BlockStateMessagePack state;
            using (BlockStateProfilerMarkers.DeserializeBlockState.Auto()) state = MessagePackSerializer.Deserialize<BlockStateMessagePack>(stateBytes);
            block.ApplyBlockState(state);
        }

        private bool TryGetPlayerPosition(out Vector3 position)
        {
            var player = _playerSystemContainer.PlayerObjectController;
            position = player == null ? Vector3.zero : player.Position;
            return player != null;
        }
    }
}
