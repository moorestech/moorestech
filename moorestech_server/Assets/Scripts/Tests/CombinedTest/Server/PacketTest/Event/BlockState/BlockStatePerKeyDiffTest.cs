using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // ブロック状態の束に、前回から変わった項目だけが載ることを確かめる(ADR 0109)
    // Verifies the block-state bundle carries only the items changed since the last send (ADR 0109)
    public class BlockStatePerKeyDiffTest
    {
        private const int PlayerId = 1;
        private static readonly Vector3Int Pos = new(3, 0, 3);

        private static (ChangeBlockStateEventPacket packet, CapturedEventSink sink, WorldBlockData blockData) Setup()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            // シャフトは自分ではブロック状態を出さない。台帳が本物の項目を覚えないので、テストが作った項目だけで検証できる
            // A shaft reports no block state of its own, so the ledger holds no real items and the test's hand-made items are checked in isolation
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, Pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            var sink = EventTestUtil.RegisterCaptureSink(serviceProvider, PlayerId);
            // 設置のtickを流し切ってから始める
            // Flush the placement tick before starting
            GameUpdater.UpdateOneTick();
            sink.TakeAll();
            return (serviceProvider.GetService<ChangeBlockStateEventPacket>(), sink, ServerContext.WorldBlockDatastore.GetOriginPosBlock(Pos));
        }

        private static BlockState State(byte a, byte b)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["ItemA"] = new[] { a }, ["ItemB"] = new[] { b } }, new HashSet<string>());
        }

        [Test]
        public void 変わった項目だけが束に載る()
        {
            var (packet, sink, blockData) = Setup();

            // 1回目はどちらの項目も初めてなので両方載る
            // The first time both items are new, so both are carried
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var first = EventTestUtil.ExtractBlockStates(sink.TakeAll());
            Assert.AreEqual(1, first.Count);
            Assert.AreEqual(2, first[0].CurrentStateDetail.Count);
            Assert.AreEqual(BlockStateMessageKind.Changed, first[0].Kind);

            // ItemB だけ変えると ItemB だけが載る
            // Changing only ItemB carries only ItemB
            packet.QueueChangedState((State(1, 2), blockData));
            EventTestUtil.CommitBlockStates();
            var second = EventTestUtil.ExtractBlockStates(sink.TakeAll());
            Assert.AreEqual(1, second.Count);
            CollectionAssert.AreEquivalent(new[] { "ItemB" }, second[0].CurrentStateDetail.Keys);
            CollectionAssert.AreEqual(new byte[] { 2 }, second[0].CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 何も変わっていなければ束を送らない()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();

            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, EventTestUtil.ExtractBlockStates(sink.TakeAll()).Count);
        }

        [Test]
        public void 初回取得は全項目を載せ全項目の種類で送る()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();

            // 何も変わっていなくても、初回取得は全項目を載せる
            // The initial pull carries every item even though nothing changed
            packet.QueueStateForInitialPull((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var states = EventTestUtil.ExtractBlockStates(sink.TakeAll());

            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(2, states[0].CurrentStateDetail.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, states[0].Kind);
        }

        [Test]
        public void 同じtickの途中の変化は発生順に残り上書きすると最後の値になる()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            packet.QueueChangedState((State(2, 1), blockData));
            packet.QueueChangedState((State(3, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var states = EventTestUtil.ExtractBlockStates(sink.TakeAll());

            Assert.AreEqual(3, states.Count);
            CollectionAssert.AreEquivalent(new[] { "ItemA" }, states[1].CurrentStateDetail.Keys);
            var merged = EventTestUtil.MergeBlockStates(states, Pos);
            CollectionAssert.AreEqual(new byte[] { 3 }, merged["ItemA"]);
            CollectionAssert.AreEqual(new byte[] { 1 }, merged["ItemB"]);
        }

        [Test]
        public void 項目が消えたらエラーログを出す()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));

            LogAssert.Expect(LogType.Error, new Regex("stopped reporting state item 'ItemB'"));
            packet.QueueChangedState((new BlockState(new Dictionary<string, byte[]> { ["ItemA"] = new byte[] { 1 } }, new HashSet<string>()), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();
        }
    }
}
