using System;
using System.Collections.Generic;
using Game.Block.Interface.State;
using MessagePack;
using Server.Util.MessagePack;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // ブロック状態1件の送信の種類
    // The kind of one block-state send
    public enum BlockStateMessageKind
    {
        // 全員向けの、前回から変わった項目
        // Items changed since the last send, for everyone
        Changed = 0,

        // 初回取得への返答(全員向けの全項目)。受け手はこれを1回受け取るまで、そのブロックの状態処理を呼ばない
        // The reply to the initial pull (every broadcast item); the receiver calls no state processor for the block until it has received one
        Full = 1,

        // そのブロックの画面を開いているプレイヤーにだけ届く項目
        // Items delivered only to players who have the block's screen open
        OpenScreen = 2,
    }

    // ブロック1つの状態の通信形。載っているのはその送信で届ける項目だけで、受け手は保持している状態へ項目単位で上書きする
    // Wire form of one block's state; it carries only the items of that send, and the receiver overwrites its held state item by item
    [MessagePackObject]
    public class BlockStateMessagePack
    {
        /// <summary>
        /// key Component key, value Component state
        /// </summary>
        [Key(0)] public Dictionary<string, byte[]> CurrentStateDetail { get; set; }

        [Key(1)] public Vector3IntMessagePack Position { get; set; }

        [Key(2)] public BlockStateMessageKind Kind { get; set; }

        public TBlockState GetStateDetail<TBlockState>(string stateKey)
        {
            return CurrentStateDetail.GetStateDetail<TBlockState>(stateKey);
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public BlockStateMessagePack()
        {
        }

        // 全項目を載せる(直接応答のプロトコルとテスト用)
        // Carries every item (for the direct-response protocols and tests)
        public BlockStateMessagePack(BlockState state, Vector3Int pos)
        {
            CurrentStateDetail = state.CurrentStateDetails;
            Position = new Vector3IntMessagePack(pos);
            Kind = BlockStateMessageKind.Full;
        }

        public BlockStateMessagePack(Dictionary<string, byte[]> details, Vector3Int pos, BlockStateMessageKind kind)
        {
            CurrentStateDetail = details;
            Position = new Vector3IntMessagePack(pos);
            Kind = kind;
        }
    }

    // 1tick分の状態の束。発生順に並び、同じ座標が複数回載りうる。送信側はBlockStateBundleWriterで同じバイト列を手組みする
    // One tick's bundle of block states in the order they happened, possibly several per position; the sender hand-builds the same bytes in BlockStateBundleWriter
    [MessagePackObject]
    public class BlockStatesTickBundleMessagePack
    {
        [Key(0)] public BlockStateMessagePack[] States { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public BlockStatesTickBundleMessagePack()
        {
        }

        public BlockStatesTickBundleMessagePack(BlockStateMessagePack[] states)
        {
            States = states;
        }
    }
}
