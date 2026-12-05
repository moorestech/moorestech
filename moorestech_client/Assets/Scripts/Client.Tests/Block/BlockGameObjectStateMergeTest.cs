using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor;
using NUnit.Framework;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Tests.Block
{
    // 届いた項目が保持している状態へ項目単位で上書きされ、状態処理は全項目を受け取った後だけ呼ばれることを確かめる(ADR 0109)
    // Verifies arrived items overwrite the held state item by item, and state processors run only after a full state arrived (ADR 0109)
    public class BlockGameObjectStateMergeTest
    {
        private GameObject _blockObject;
        private BlockGameObject _block;
        private RecordingProcessor _processor;

        [SetUp]
        public void SetUp()
        {
            _blockObject = new GameObject("block");
            _block = _blockObject.AddComponent<BlockGameObject>();
            _processor = new RecordingProcessor();
            _block.BlockStateChangeProcessors.Add(_processor);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_blockObject);
        }

        private static BlockStateMessagePack Message(BlockStateMessageKind kind, params (string key, byte value)[] items)
        {
            var details = new Dictionary<string, byte[]>();
            foreach (var (key, value) in items) details[key] = new[] { value };
            return new BlockStateMessagePack(details, Vector3Int.zero, kind);
        }

        [Test]
        public void 変わった項目だけが届いてもほかの項目は保持される()
        {
            _block.ApplyBlockState(Message(BlockStateMessageKind.Full, ("ItemA", 1), ("ItemB", 1)));
            _block.ApplyBlockState(Message(BlockStateMessageKind.Changed, ("ItemB", 2)));

            Assert.AreEqual(2, _processor.Calls);
            CollectionAssert.AreEqual(new byte[] { 1 }, _processor.Last.CurrentStateDetail["ItemA"]);
            CollectionAssert.AreEqual(new byte[] { 2 }, _processor.Last.CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 全項目を受け取る前に届いた項目は保持するが状態処理は呼ばない()
        {
            _block.ApplyBlockState(Message(BlockStateMessageKind.Changed, ("ItemB", 5)));
            Assert.AreEqual(0, _processor.Calls);

            // 全項目(ItemA だけ)が届くと、先に届いていた ItemB も含めた全体で呼ばれる
            // When the full state (ItemA only) arrives, the processor gets the whole including the earlier ItemB
            _block.ApplyBlockState(Message(BlockStateMessageKind.Full, ("ItemA", 1)));
            Assert.AreEqual(1, _processor.Calls);
            CollectionAssert.AreEqual(new byte[] { 5 }, _processor.Last.CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 何も届いていないブロックの項目は既定値で読める()
        {
            // 最小構成: 状態を1つも受け取っていないブロック
            // The minimal case: a block that has received no state at all
            Assert.IsNull(_block.GetStateDetail<byte[]>("ItemA"));
        }

        [Test]
        public void 一度も開いていないブロック宛ての画面用の項目は捨てる()
        {
            _block.ApplyBlockState(Message(BlockStateMessageKind.Full, ("WireItem", 1)));
            var callsBefore = _processor.Calls;

            _block.ApplyBlockState(Message(BlockStateMessageKind.OpenScreen, ("MachineItem", 7)));

            Assert.IsNull(_block.GetStateDetail<byte[]>("MachineItem"));
            Assert.AreEqual(callsBefore, _processor.Calls, "discarded items notify nobody");
        }

        private sealed class RecordingProcessor : IBlockStateChangeProcessor
        {
            public int Calls { get; private set; }
            public BlockStateMessagePack Last { get; private set; }

            public void Initialize(BlockGameObject blockGameObject) { }

            public void OnChangeState(BlockStateMessagePack blockState)
            {
                Calls++;
                Last = blockState;
            }
        }
    }
}
