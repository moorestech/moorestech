using System;
using System.Collections.Generic;
using System.Text;
using Game.Block.Blocks.ElectricWire;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Interface.State;
using Game.Gear.Common;
using MessagePack;
using UnityEngine;

namespace Client.Game.InGame.World.BlockState
{
    // 束の中の1件。座標と、ペイロード内のバイト範囲と、遠い時に後回しにしてよいか
    // One entry of a bundle: its position, its byte range in the payload, and whether it may be deferred when far
    public readonly struct BlockStateBundleEntry
    {
        public readonly Vector3Int Position;
        public readonly int Offset;
        public readonly int Length;
        public readonly bool IsDeferrable;

        public BlockStateBundleEntry(Vector3Int position, int offset, int length, bool isDeferrable)
        {
            Position = position;
            Offset = offset;
            Length = length;
            IsDeferrable = isDeferrable;
        }
    }

    /// <summary>
    /// 状態の束を辞書や文字列を作らずに読み、各件の座標とバイト範囲だけを取り出す。
    /// 束は毎tick約400件・約90KBで、全件を復号すると1フレーム約120KBのGCを生んでいた（実ワールドで実測）。
    /// Reads a state bundle without building dictionaries or strings, extracting only each entry's position and byte range.
    /// A bundle is ~400 entries / ~90KB per tick, and decoding every entry produced ~120KB of GC per frame (measured on the real world).
    /// </summary>
    public static class BlockStateBundleReader
    {
        // 見た目だけに効き、毎tick大量に届く種類。これだけで出来た状態は遠ければ後回しにしてよい
        // Display-only kinds that arrive in bulk every tick; a state made only of these may be deferred when far
        private static readonly byte[][] DeferrableKeys =
        {
            Encoding.UTF8.GetBytes(ElectricWireStateDetail.BlockStateDetailKey),
            Encoding.UTF8.GetBytes(CommonMachineBlockStateDetail.BlockStateDetailKey),
            Encoding.UTF8.GetBytes(MachineBlockStateDetail.BlockStateDetailKey),
            Encoding.UTF8.GetBytes(FluidMachineInventoryStateDetail.BlockStateDetailKey),
            Encoding.UTF8.GetBytes(GearStateDetail.BlockStateDetailKey),
            Encoding.UTF8.GetBytes(PowerGeneratorStateDetail.StateDetailKey),
            Encoding.UTF8.GetBytes(FuelGearGeneratorBlockStateDetail.FuelGearGeneratorBlockStateDetailKey),
            Encoding.UTF8.GetBytes(PumpBlockStateDetail.BlockStateDetailKey),
        };

        // 形は送信側のBuildBundlePayloadと同じ: [ [ [ {key: bytes}, [x, y, z] ], ... ] ]
        // Same layout as the sender's BuildBundlePayload: [ [ [ {key: bytes}, [x, y, z] ], ... ] ]
        public static void Read(byte[] payload, List<BlockStateBundleEntry> result)
        {
            result.Clear();
            var reader = new MessagePackReader(new ReadOnlyMemory<byte>(payload));
            reader.ReadArrayHeader();
            var count = reader.ReadArrayHeader();
            for (var i = 0; i < count; i++)
            {
                var offset = (int)reader.Consumed;
                reader.ReadArrayHeader();
                var isDeferrable = ReadKeysAreDeferrable(ref reader);
                reader.ReadArrayHeader();
                var position = new Vector3Int(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                result.Add(new BlockStateBundleEntry(position, offset, (int)reader.Consumed - offset, isDeferrable));
            }

            #region Internal

            bool ReadKeysAreDeferrable(ref MessagePackReader mapReader)
            {
                var all = true;
                var entries = mapReader.ReadMapHeader();
                for (var e = 0; e < entries; e++)
                {
                    var key = mapReader.ReadStringSequence();
                    if (all && !IsDeferrableKey(key.HasValue ? key.Value.FirstSpan : ReadOnlySpan<byte>.Empty)) all = false;
                    mapReader.Skip();
                }
                return all;
            }

            bool IsDeferrableKey(ReadOnlySpan<byte> key)
            {
                foreach (var deferrable in DeferrableKeys)
                    if (key.SequenceEqual(deferrable)) return true;
                return false;
            }

            #endregion
        }
    }
}
