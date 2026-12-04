using System.Collections.Generic;
using Client.Game.InGame.GearNetwork;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UniRx;

namespace Client.Tests.GearNetwork
{
    // 網を作り直した tick(差分→作り直し後の全量の順に適用された直後)に、歯車の読み出しが計算前の 0 にならないことを確かめる(ADR 0109)
    // Verifies gear reads never return the uncomputed 0 on a rebuilt tick (right after a diff then the rebuilt full state are applied) (ADR 0109)
    public class GearNetworkClientCacheReadTest
    {
        private static readonly BlockInstanceId GearId = new(2);

        // 発電機(BlockInstanceId 1, 歯10)と歯車(BlockInstanceId 2, 歯20)が噛み合う全量
        // A full state where a generator (BlockInstanceId 1, 10 teeth) meshes with a gear (BlockInstanceId 2, 20 teeth)
        private static GearNetworkFullState CreateFullState(float generatorRpm)
        {
            var gears = new[]
            {
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, generatorRpm, 100f),
                new GearSimGearSpec(2, true, 20, false, true, GearSimConsumption.None, 1f, 0f, 0f),
            };
            return GearNetworkFullStateCapture.Capture(GearSimGraphBuilder.Build(gears, new[] { 0, 1, 2 }, new[] { 1, 0 }, new[] { true, true }));
        }

        [Test]
        public void 計算済みの複製が無い間は歯車を読めない()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsFalse(cache.TryReadGear(GearId, out _));

            // 途中参加の全量を組んだだけ(まだ1回も計算していない)
            // Only the join-time full state is assembled (nothing computed yet)
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsFalse(cache.TryReadGear(GearId, out _));
            Assert.IsFalse(cache.TryReadNetwork(GearId, out _));

            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.TryReadGear(GearId, out var reading));
            Assert.AreEqual(5f, reading.CurrentRpm);
        }

        [Test]
        public void 網を作り直したtickは作り直す前の値が読め次のtickで新しい値になる()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));

            // 実際の並び: 同じ tick の歯車差分 → 作り直し後の全量(計算前)。この直後に読んでも 0 でなく、作り直す前の 5
            // The real order: that tick's gear diff, then the rebuilt (uncomputed) full state; a read right after yields the pre-rebuild 5, not 0
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.AreNotSame(cache.Replica, cache.ReadableReplica);
            Assert.IsTrue(cache.TryReadGear(GearId, out var duringRebuild));
            Assert.AreEqual(5f, duringRebuild.CurrentRpm);
            Assert.IsTrue(cache.TryReadNetwork(GearId, out var networkDuringRebuild));
            Assert.AreEqual(GearNetworkStopReason.None, networkDuringRebuild.StopReason);

            // 次の tick の差分で計算した後は、新しい網の値
            // After the next tick's diff computes, the new network's values
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.TryReadGear(GearId, out var afterRebuild));
            Assert.AreEqual(10f, afterRebuild.CurrentRpm);
        }

        [Test]
        public void 網の作り直しが3tick続いても版の通知のたびに最新の計算済みの値が読める()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // UI は版の通知を受けて読み直す。通知のたびに読んだ値を記録する(計算済みの複製が無い最初の通知は読めないので記録しない)
            // The UI re-reads on each version notification; record what each notification reads (the first one, before any computed replica, reads nothing)
            var readRpms = new List<float>();
            using var subscription = cache.OnReplicaVersionChanged.Subscribe(_ =>
            {
                if (cache.TryReadGear(GearId, out var reading)) readRpms.Add(reading.CurrentRpm);
            });

            // 毎tick「その tick の差分 → 作り直し後の全量(計算前)」。通知は差分と全量で1回ずつ、tick ごとに2回
            // Every tick: "that tick's diff, then a rebuilt (uncomputed) full state"; one notification each, two per tick
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(40f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(80f)));

            CollectionAssert.AreEqual(new[] { 5f, 5f, 10f, 10f, 20f, 20f }, readRpms, "every notification reads the value computed on that tick, never 0 and never stale");
        }
    }
}
