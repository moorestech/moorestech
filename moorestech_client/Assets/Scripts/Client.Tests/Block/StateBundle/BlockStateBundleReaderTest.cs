using System;
using System.Collections.Generic;
using Client.Game.InGame.World.BlockState;
using Game.Block.Blocks.ElectricWire;
using Game.Block.Interface.State;
using MessagePack;
using NUnit.Framework;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Tests.Block.StateBundle
{
    // 束を復号せずに読んだ各件が、座標・バイト範囲・後回し可否の点で全件復号と一致することを確かめる
    // Verifies that reading a bundle without decoding matches full decoding in position, byte range and deferrability
    public class BlockStateBundleReaderTest
    {
        [Test]
        public void EntriesMatchFullDeserialization()
        {
            // 見た目だけの種類だけの件、他の種類を含む件、同じ座標の2件目を並べる
            // Line up a display-only entry, an entry with another kind, and a second entry at the same position
            var displayOnly = new Dictionary<string, byte[]> { { ElectricWireStateDetail.BlockStateDetailKey, new byte[] { 1, 2, 3 } }, { CommonMachineBlockStateDetail.BlockStateDetailKey, new byte[] { 4 } } };
            var withOther = new Dictionary<string, byte[]> { { CommonMachineBlockStateDetail.BlockStateDetailKey, new byte[] { 5 } }, { "TrainStationName", new byte[] { 6, 7 } } };
            var states = new[]
            {
                new BlockStateMessagePack(new BlockState(displayOnly), new Vector3Int(10, -2, 300)),
                new BlockStateMessagePack(new BlockState(withOther), new Vector3Int(-5, 0, 7)),
                new BlockStateMessagePack(new BlockState(displayOnly), new Vector3Int(10, -2, 300)),
            };
            var payload = MessagePackSerializer.Serialize(new BlockStatesTickBundleMessagePack(states));

            var entries = new List<BlockStateBundleEntry>();
            BlockStateBundleReader.Read(payload, entries);

            Assert.AreEqual(3, entries.Count);
            for (var i = 0; i < states.Length; i++)
            {
                Assert.AreEqual((Vector3Int)states[i].Position, entries[i].Position);
                var decoded = MessagePackSerializer.Deserialize<BlockStateMessagePack>(new ReadOnlyMemory<byte>(payload, entries[i].Offset, entries[i].Length));
                Assert.AreEqual((Vector3Int)states[i].Position, (Vector3Int)decoded.Position);
                CollectionAssert.AreEquivalent(states[i].CurrentStateDetail.Keys, decoded.CurrentStateDetail.Keys);
            }
            Assert.IsTrue(entries[0].IsDeferrable);
            Assert.IsFalse(entries[1].IsDeferrable);
            Assert.IsTrue(entries[2].IsDeferrable);
        }
    }
}
