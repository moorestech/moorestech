using System.Buffers;
using System.Collections.Generic;
using Game.Block.Interface.State;
using MessagePack;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // ブロック状態の1件の直列化と、束のバイト列の手組み。全員向けと画面を開いている人向けの両方がここを通る
    // Serializes one block state and hand-builds the bundle bytes; both the broadcast and the open-screen deliveries go through here
    internal static class BlockStateBundleWriter
    {
        // 状態の全項目を items へ写す(呼び手の使い回しのリスト)
        // Copies every item of the state into items (the caller's reused list)
        public static void CollectAll(BlockState state, List<KeyValuePair<string, byte[]>> items)
        {
            items.Clear();
            foreach (var detail in state.CurrentStateDetails) items.Add(detail);
        }

        // items を、全員向け(everyone)と画面を開いた人向け(openScreen)へ振り分ける(どちらも呼び手の使い回しのリスト。無い側は空のまま)。配り先は状態を出した側の宣言(state.OpenScreenOnlyKeys)で決まる
        // Splits items into everyone and openScreen (both the caller's reused lists; a side without items stays empty); the target comes from the reporter's declaration (state.OpenScreenOnlyKeys)
        public static void SplitByDelivery(List<KeyValuePair<string, byte[]>> items, BlockState state, List<KeyValuePair<string, byte[]>> everyone, List<KeyValuePair<string, byte[]>> openScreen)
        {
            everyone.Clear();
            openScreen.Clear();
            foreach (var item in items)
            {
                if (state.OpenScreenOnlyKeys.Contains(item.Key)) openScreen.Add(item);
                else everyone.Add(item);
            }
        }

        public static byte[] SerializeState(List<KeyValuePair<string, byte[]>> items, Vector3Int pos, BlockStateMessageKind kind)
        {
            var details = new Dictionary<string, byte[]>(items.Count);
            foreach (var item in items) details[item.Key] = item.Value;
            return MessagePackSerializer.Serialize(new BlockStateMessagePack(details, pos, kind));
        }

        // 溜めたバイト列を継ぎ、BlockStatesTickBundleMessagePackと同じバイト列を組む（1件1回のシリアライズで済ませるため）
        // Splices the queued bytes into the exact bytes of BlockStatesTickBundleMessagePack, so each state is serialized only once
        public static byte[] BuildBundle(List<(Vector3Int pos, byte[] payload)> states)
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new MessagePackWriter(buffer);

            // 外箱は[States]の1要素配列、Statesは各BlockStateMessagePackの配列
            // The outer object is the one-element array [States]; States is the array of BlockStateMessagePack
            writer.WriteArrayHeader(1);
            writer.WriteArrayHeader(states.Count);
            foreach (var (_, statePayload) in states) writer.WriteRaw(statePayload);
            writer.Flush();

            return buffer.WrittenSpan.ToArray();
        }
    }
}
