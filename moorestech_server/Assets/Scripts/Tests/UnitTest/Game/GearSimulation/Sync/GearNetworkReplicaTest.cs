using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;

namespace Tests.UnitTest.Game.GearSimulation.Sync
{
    public class GearNetworkReplicaTest
    {
        // 発電機(歯10・10rpm)—歯車(歯20)—シャフト、と、離れた発電機なしの歯車2つ
        // generator (10 teeth, 10 rpm) - gear (20 teeth) - shaft, plus two detached gears without a generator
        private static GearSimGraph BuildServerGraph(out int generator, out int gear)
        {
            var graphs = new GearSimTestGraphs();
            generator = graphs.AddGenerator(10, 10f, 100f);
            gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            var shaft = graphs.AddShaft();
            var loneA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var loneB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            graphs.Connect(gear, shaft, false);
            graphs.Connect(loneA, loneB, true);
            return graphs.Build();
        }

        // サーバー役: 記録した差分を取り出して適用し、1tick計算する(本番の歯車tickと同じ順)
        // The server role: take the recorded diff, apply it, compute one tick (the same order as the production gear tick)
        private static GearTickDiff ServerTick(GearSimGraph server, GearNetworkDiffRecorder recorder)
        {
            var diff = recorder.TakeTickDiff();
            Assert.IsTrue(GearTickDiffApplier.Apply(server, diff));
            GearSimStepper.Step(server);
            return diff;
        }

        [Test]
        public void 計算前の全量から組んだ複製は差分だけでサーバーと同じハッシュを保つ()
        {
            var server = BuildServerGraph(out var generator, out var gear);
            var recorder = new GearNetworkDiffRecorder();
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));

            // tick1: 入力の変化なし(全網の初回計算)
            // tick 1: no input change (the first computation of every network)
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);

            // tick2: 発電機が止まる
            // tick 2: the generator stops
            recorder.RecordGeneratorOutput(generator, 0f, 0f);
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(GearNetworkStopReason.NoGeneration, replica.Graph.NetworkStates[0].StopReason);

            // tick3: 発電機が20rpmで再開し、同じtickに消費側の要求倍率が2回変わる(最後の値が残る)
            // tick 3: the generator restarts at 20 rpm and the consumer's rate changes twice in the same tick (the last value stays)
            recorder.RecordGeneratorOutput(generator, 20f, 100f);
            recorder.RecordTorqueRequestRate(gear, 0.9f);
            recorder.RecordTorqueRequestRate(gear, 0.2f);
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(10f, replica.Graph.ReadGear(gear).CurrentRpm);
            Assert.AreEqual(0.2f, replica.Graph.GearTorqueRequestRates[gear]);
        }

        [Test]
        public void 計算済みで入力待ちのある全量から組んだ複製もサーバーと同じ結果になる()
        {
            // 途中参加の形: サーバーは1tick計算済みで、次のtickへ持ち越す入力が記録器に残っている
            // The join shape: the server has computed one tick and its recorder holds inputs carried into the next tick
            var server = BuildServerGraph(out var generator, out var gear);
            var recorder = new GearNetworkDiffRecorder();
            ServerTick(server, recorder);
            recorder.RecordTorqueRequestRate(gear, 0.5f);

            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);

            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(server.NetworkStates[0].DemandPower, replica.Graph.NetworkStates[0].DemandPower);
            Assert.IsTrue(replica.Graph.NetworkHasOrigin[0]);
            Assert.AreEqual(generator, replica.Graph.NetworkOriginGears[0]);
            // 発電機の無い網は、全量を経ても「原点なし」のまま
            // The generator-less network stays without an origin through the full state
            Assert.IsFalse(replica.Graph.NetworkHasOrigin[1]);
        }

        [Test]
        public void 範囲外の歯車番号の差分は食い違いとしてfalseを返す()
        {
            var server = BuildServerGraph(out _, out _);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            var diff = new GearTickDiff();
            diff.AddTorqueRequestRate(999, 1f);

            LogAssert.Expect(LogType.Error, new Regex("torque request rate for gear 999"));
            Assert.IsFalse(replica.Tick(diff));
        }

        [Test]
        public void 発電機でない歯車への出力の差分は食い違いとしてfalseを返す()
        {
            var server = BuildServerGraph(out _, out var gear);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            var diff = new GearTickDiff();
            diff.AddGeneratorOutput(gear, 10f, 10f);

            LogAssert.Expect(LogType.Error, new Regex("generator output for gear"));
            Assert.IsFalse(replica.Tick(diff));
        }

        [Test]
        public void 網の数が接続と合わない全量は組み立てに失敗する()
        {
            var server = BuildServerGraph(out _, out _);
            var captured = GearNetworkFullStateCapture.Capture(server);
            var broken = new GearNetworkFullState(captured.Gears, captured.ConnectionStarts, captured.ConnectionTargets, captured.ConnectionIsReverse, new GearNetworkSnapshot[1]);

            LogAssert.Expect(LogType.Error, new Regex("full state carries 1 networks"));
            Assert.IsFalse(GearNetworkReplicaAssembler.TryAssemble(broken, out var replica));
            Assert.IsNull(replica);
        }

        [Test]
        public void 原点の無い網の原点の歯車番号は必ず0()
        {
            // ハッシュは原点の有無と番号の両方を混ぜる。「無いときの番号は 0」が崩れると、同じ状態でもハッシュが食い違う
            // The hash mixes both the presence and the index of the origin; if "index is 0 when absent" breaks, equal states hash differently
            var server = BuildServerGraph(out var generator, out _);
            AssertOriginIndexIsZeroWhenAbsent(server, "fresh graph");

            GearSimStepper.Step(server);
            AssertOriginIndexIsZeroWhenAbsent(server, "after the first step");
            Assert.IsTrue(server.NetworkHasOrigin[0]);

            // 原点を持った網を捨てた直後(発電機が居なくなった網の扱い)
            // Right after a network that had an origin is cleared (how a network that lost its generators is treated)
            GearSimRotationTraversal.Clear(server, 0);
            AssertOriginIndexIsZeroWhenAbsent(server, "after Clear");
            Assert.AreEqual(0, server.NetworkOriginGears[0]);

            // 全量の切り出しと、そこから組んだ複製
            // The captured full state and the replica assembled from it
            var captured = GearNetworkFullStateCapture.Capture(server);
            foreach (var network in captured.Networks)
            {
                if (!network.HasOrigin) Assert.AreEqual(0, network.OriginGearIndex, "captured snapshot");
            }
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(captured, out var replica));
            AssertOriginIndexIsZeroWhenAbsent(replica.Graph, "assembled replica");
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));

            #region Internal

            static void AssertOriginIndexIsZeroWhenAbsent(GearSimGraph graph, string label)
            {
                for (var n = 0; n < graph.NetworkCount; n++)
                {
                    if (!graph.NetworkHasOrigin[n]) Assert.AreEqual(0, graph.NetworkOriginGears[n], $"{label}: network {n}");
                }
            }

            #endregion
        }

        [Test]
        public void 歯車0個の全量からも空の複製を組めて空の差分で進む()
        {
            // 最小構成: 歯車が1つも無いワールド
            // The minimal case: a world without any gear
            var empty = GearSimGraph.CreateEmpty();
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(empty), out var replica));
            Assert.IsTrue(replica.Tick(new GearTickDiff()));
            Assert.AreEqual(GearNetworkStateHash.Compute(empty), GearNetworkStateHash.Compute(replica.Graph));
        }

        [Test]
        public void 記録器は取り出した差分を次に取り出すまで保ち作り直しで溜めた分を捨てる()
        {
            var recorder = new GearNetworkDiffRecorder();
            recorder.RecordTorqueRequestRate(1, 0.5f);
            var first = recorder.TakeTickDiff();
            recorder.RecordTorqueRequestRate(2, 0.7f);
            Assert.AreEqual(1, first.TorqueRequestRateCount);
            Assert.AreEqual(1, first.TorqueRequestRateGearIndices[0]);

            recorder.Clear();
            Assert.IsTrue(recorder.TakeTickDiff().IsEmpty);
        }
    }
}
