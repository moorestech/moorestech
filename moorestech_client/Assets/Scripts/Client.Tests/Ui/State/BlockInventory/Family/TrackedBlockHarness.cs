using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Tests.Common;
using Client.Ui.State.BlockDetail;
using Game.Block.Interface;
using MessagePack;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;

namespace Client.Tests.Ui.State.BlockInventory.Family
{
    /// <summary>
    /// 追跡ブロックの試験用の組み立て
    /// Test rig moving the tracked block and its two notifications by hand, without real tracking
    /// </summary>
    internal sealed class TrackedBlockHarness
    {
        // 追跡の依存は使わない（Initialize を呼ばないので触れられない）
        // The tracker's dependencies are never touched since Initialize is not called
        public readonly OpenBlockDetailTracker Tracker = new(null, null, null, null);
        private readonly List<GameObject> _roots = new();

        // 状態詳細（鍵とシリアライズ済みの値）を持つブロックを作る
        // Creates a block carrying state details (key and serialized value)
        public BlockGameObject CreateBlock(Vector3Int position, BlockMasterElement master, params (string key, object detail)[] details)
        {
            var root = new GameObject("tracked-block");
            _roots.Add(root);
            var block = root.AddComponent<BlockGameObject>();
            var states = new Dictionary<string, byte[]>();
            foreach (var (key, detail) in details) states[key] = MessagePackSerializer.Serialize(detail.GetType(), detail);
            TestReflection.SetField(block, "<BlockPosInfo>k__BackingField", new BlockPositionInfo(position, BlockDirection.North, Vector3Int.one));
            TestReflection.SetField(block, "<BlockMasterElement>k__BackingField", master);
            SetStates(block, states);
            return block;
        }

        public void ReplaceStates(BlockGameObject block, params (string key, object detail)[] details)
        {
            var states = new Dictionary<string, byte[]>();
            foreach (var (key, detail) in details) states[key] = MessagePackSerializer.Serialize(detail.GetType(), detail);
            SetStates(block, states);
        }

        // 追跡替え（null は閉）
        // Track a different block (null means closed)
        public void Track(BlockGameObject block)
        {
            TestReflection.SetField(Tracker, "<TrackedBlock>k__BackingField", block);
            TestReflection.GetField<Subject<BlockGameObject>>(Tracker, "_onTrackedBlockChanged").OnNext(block);
        }

        public void NotifyStateChanged()
        {
            TestReflection.GetField<Subject<Unit>>(Tracker, "_onTrackedBlockStateChanged").OnNext(Unit.Default);
        }

        public void Dispose()
        {
            foreach (var root in _roots) Object.DestroyImmediate(root);
            _roots.Clear();
        }

        // 保持している状態の中身を丸ごと差し替える(状態処理も通知も呼ばない)
        // Replaces the whole held state (calls no state processor nor notification)
        private static void SetStates(BlockGameObject block, Dictionary<string, byte[]> states)
        {
            TestReflection.GetField<HeldBlockState>(block, "_heldBlockState").State.CurrentStateDetail = states;
        }
    }
}
