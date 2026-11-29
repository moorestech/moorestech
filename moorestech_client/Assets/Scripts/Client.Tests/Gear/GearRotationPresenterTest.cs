using System.Collections.Generic;
using System.Reflection;
using Client.Game.InGame.Block;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.GearNetwork.View;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.Gear
{
    public class GearRotationPresenterTest
    {
        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        // 発電機(BlockInstanceId 1, 歯10, 10rpm)と歯車(BlockInstanceId 2, 歯20)が噛み合う全量
        // A full state where a generator (BlockInstanceId 1, 10 teeth, 10 rpm) meshes with a gear (BlockInstanceId 2, 20 teeth)
        private static GearNetworkFullState CreateFullState(float generatorRpm)
        {
            var gears = new[]
            {
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, generatorRpm, 100f),
                new GearSimGearSpec(2, true, 20, false, true, GearSimConsumption.None, 1f, 0f, 0f),
            };
            var graph = GearSimGraphBuilder.Build(gears, new[] { 0, 1, 2 }, new[] { 1, 0 }, new[] { true, true });
            return GearNetworkFullStateCapture.Capture(graph);
        }

        private (BlockGameObjectDataStore store, RecordingReceiver receiver) CreateStoreWithGearBlock(int blockInstanceId)
        {
            var storeObject = new GameObject("store");
            _created.Add(storeObject);
            var store = storeObject.AddComponent<BlockGameObjectDataStore>();
            var blockObject = new GameObject("gear block");
            _created.Add(blockObject);
            var block = blockObject.AddComponent<BlockGameObject>();
            var receiver = blockObject.AddComponent<RecordingReceiver>();
            RegisterBlock(store, new BlockInstanceId(blockInstanceId), block);
            return (store, receiver);
        }

        [Test]
        public void 複製が1tick進んだ回に歯車の回転が受け口へ届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // 全量を組んだだけでは押し込まない(計算前の複製は回転数0のため)
            // Assembling the full state alone pushes nothing (an uncomputed replica reads rpm 0)
            presenter.UpdateAll();
            Assert.AreEqual(0, receiver.Count);

            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(1, receiver.Count);
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);
            Assert.IsFalse(receiver.Last.IsClockwise);

            // 複製が進んでいないフレームは押し込まない
            // A frame without a replica tick pushes nothing
            presenter.UpdateAll();
            Assert.AreEqual(1, receiver.Count);
        }

        [Test]
        public void 網の作り直しが3tick続いても毎tickその時点の計算済みの値が届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // 毎tick「その tick の差分 → 作り直し後の全量(計算前)」が届く(連続設置・連続撤去)。発電機の回転数は作り直しのたびに倍
            // Every tick brings "that tick's diff, then a rebuilt (uncomputed) full state" (continuous placing/removing); the generator rpm doubles per rebuild
            var rebuiltGeneratorRpms = new[] { 20f, 40f, 80f };
            var expectedGearRpms = new[] { 5f, 10f, 20f };
            for (var tick = 0; tick < 3; tick++)
            {
                Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
                Assert.IsTrue(cache.ApplyFullState(CreateFullState(rebuiltGeneratorRpms[tick])));
                presenter.UpdateAll();

                Assert.AreEqual(tick + 1, receiver.Count, $"tick {tick}: the display keeps updating during consecutive rebuilds");
                Assert.AreEqual(expectedGearRpms[tick], receiver.Last.CurrentRpm, $"tick {tick}: the value computed on that tick, never 0");
            }
        }

        [Test]
        public void 網を作り直したtickはそのtickに計算した値が届き次のtickで新しい網の値が届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);

            // 作り直したtickの実際の並び: 同じtickの歯車差分 → 作り直し後の全量(計算前) → 表示の更新。受け口の値は、その tick の差分で計算した 5
            // The real order of a rebuilt tick: that tick's gear diff, then the rebuilt (uncomputed) full state, then the view update; the receiver gets the 5 computed by that tick's diff
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.AreNotSame(cache.Replica, cache.ReadableReplica, "the rebuilt replica is not readable before it computes");
            presenter.UpdateAll();
            Assert.AreEqual(5f, receiver.Last.CurrentRpm, "no zero is pushed on the rebuilt tick");
            var pushesBeforeNextTick = receiver.Count;

            // 次のtickの差分で計算した回に、新しい値が届く
            // The new value arrives when the next tick's diff computes
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(pushesBeforeNextTick + 1, receiver.Count);
            Assert.AreEqual(10f, receiver.Last.CurrentRpm);
        }

        [Test]
        public void 表示物がまだ無い歯車は後から現れた回に届く()
        {
            var storeObject = new GameObject("store");
            _created.Add(storeObject);
            var store = storeObject.AddComponent<BlockGameObjectDataStore>();
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();

            // 表示物を後から登録し、複製をもう1tick進める
            // Register the block object afterwards and advance the replica one more tick
            var blockObject = new GameObject("gear block");
            _created.Add(blockObject);
            var block = blockObject.AddComponent<BlockGameObject>();
            var receiver = blockObject.AddComponent<RecordingReceiver>();
            RegisterBlock(store, new BlockInstanceId(2), block);
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();

            Assert.AreEqual(1, receiver.Count);
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);
        }

        // 表示物の登録は本番では設置イベント経由。テストは非公開の辞書へ直接足す(本番コードにテスト用の公開メソッドを足さない)
        // In production block objects are registered through placement events; the test adds straight to the private dictionary (no test-only public method in production code)
        private static void RegisterBlock(BlockGameObjectDataStore store, BlockInstanceId blockInstanceId, BlockGameObject block)
        {
            var field = typeof(BlockGameObjectDataStore).GetField("_blockObjectsByInstanceIdDictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Dictionary<BlockInstanceId, BlockGameObject>)field.GetValue(store)).Add(blockInstanceId, block);
        }

        private sealed class RecordingReceiver : MonoBehaviour, IGearRotationReceiver
        {
            public int Count { get; private set; }
            public GearRotationReading Last { get; private set; }

            public void SetGearRotation(GearRotationReading reading)
            {
                Count++;
                Last = reading;
            }
        }
    }
}
