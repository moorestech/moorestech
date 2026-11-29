using System.Buffers;
using System.Collections.Generic;
using MessagePack;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // ブロック状態の1件の直列化と、束のバイト列の手組み。全員向けと画面を開いている人向けの両方がここを通る
    // Serializes one block state and hand-builds the bundle bytes; both the broadcast and the open-screen deliveries go through here
    internal static class BlockStateBundleWriter
    {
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
