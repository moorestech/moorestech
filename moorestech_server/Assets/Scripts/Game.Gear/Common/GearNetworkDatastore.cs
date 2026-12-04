using System;
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Simulation;
using Game.Gear.Sync;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using Game.Gear.Tick;
using Game.Gear.Topology;
using UniRx;
using UnityEngine;

namespace Game.Gear.Common
{
    // 歯車の登録と、tick境界で作り直す網(配列の計算)を持つ。外部入力の変化は記録器に溜め、歯車tickの先頭でまとめて網へ書く
    // Holds gear registration and the graph rebuilt at tick boundaries; external input changes accumulate in the recorder and are written to the graph together at the head of the gear tick
    public class GearNetworkDatastore : IGearNetworkDatastore, IGearNetworkLookup
    {
        private readonly Dictionary<BlockInstanceId, IGearEnergyTransformer> _registeredGears = new();
        private readonly HashSet<IGearOverloadTickTarget> _overloadTickTargets = new();
        private readonly GearNetworkDiffRecorder _diffRecorder = new();
        private readonly Subject<Unit> _onTopologyRebuilt = new();
        private GearServerNetworkBinding _binding = GearServerNetworkBinding.CreateEmpty();
        private bool _isTopologyDirty = true;

        public IObservable<Unit> OnTopologyRebuilt => _onTopologyRebuilt;

        public void AddGear(IGearEnergyTransformer gear)
        {
            _registeredGears[gear.BlockInstanceId] = gear;
            _isTopologyDirty = true;
        }

        public void RemoveGear(IGearEnergyTransformer gear)
        {
            _registeredGears.Remove(gear.BlockInstanceId);
            _isTopologyDirty = true;
        }

        public void MarkTopologyDirty()
        {
            _isTopologyDirty = true;
        }

        public void RebuildIfDirty()
        {
            if (!_isTopologyDirty) return;

            // 登録済みの歯車から網を丸ごと作り直す。古い歯車番号で溜めた入力は捨てる(作り直しが今の値を読んでいる)
            // Rebuild the whole graph from the registered gears; inputs recorded under old gear indices are dropped (the rebuild read the current values)
            _binding = GearServerNetworkBindingBuilder.Build(_registeredGears.Values);
            _diffRecorder.Clear();
            _isTopologyDirty = false;
            _onTopologyRebuilt.OnNext(Unit.Default);
        }

        public void RegisterOverloadTickTarget(IGearOverloadTickTarget target)
        {
            _overloadTickTargets.Add(target);
        }

        public void UnregisterOverloadTickTarget(IGearOverloadTickTarget target)
        {
            _overloadTickTargets.Remove(target);
        }

        public void NotifyGeneratorOutputChanged(IGearGenerator generator)
        {
            // silent-ok: まだ網に入っていない歯車(設置したtickの末尾まで)の変化は記録しない。網の作り直しが今の値を読む / 特性テストの再構築の場面
            if (!_binding.Graph.TryGetGearIndex(generator.BlockInstanceId.AsPrimitive(), out var gearIndex)) return;
            _diffRecorder.RecordGeneratorOutput(gearIndex, generator.GenerateRpm.AsPrimitive(), generator.GenerateTorque.AsPrimitive());
        }

        public void NotifyConsumerDemandChanged(IGearEnergyTransformer consumer)
        {
            // silent-ok: まだ網に入っていない歯車の変化は記録しない。網の作り直しが今の値を読む / 特性テストの再構築の場面
            if (!_binding.Graph.TryGetGearIndex(consumer.BlockInstanceId.AsPrimitive(), out var gearIndex)) return;
            _diffRecorder.RecordTorqueRequestRate(gearIndex, consumer.TorqueRequestRate);
        }

        public bool TryGetGearNetwork(BlockInstanceId blockInstanceId, out GearNetwork network)
        {
            network = null;
            var graph = _binding.Graph;
            if (!graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            network = _binding.Networks[graph.GearNetworkIndices[gearIndex]];
            return true;
        }

        public GearNetwork GetGearNetwork(BlockInstanceId blockInstanceId)
        {
            if (TryGetGearNetwork(blockInstanceId, out var network)) return network;
            throw new KeyNotFoundException($"Gear {blockInstanceId} is not a member of any applied gear network.");
        }

        public GearNetworkFullState CaptureFullState()
        {
            return GearNetworkFullStateCapture.Capture(_binding.Graph);
        }

        public uint ComputeStateHash()
        {
            return GearNetworkStateHash.Compute(_binding.Graph);
        }

        // 溜めた入力を取り出して網へ書き、1tick計算する。返した差分はクライアントへ送る1tick分
        // Takes the accumulated inputs, writes them into the graph and computes one tick; the returned diff is that tick's send
        internal GearTickDiff StepWithPendingInputs()
        {
            var graph = _binding.Graph;
            var diff = _diffRecorder.TakeTickDiff();
            if (!GearTickDiffApplier.Apply(graph, diff)) Debug.LogError("[GearNetwork] the server recorded a gear input that its own graph cannot take; the gear diff of this tick is inconsistent.");
            Array.Copy(graph.NetworkDirty, _binding.SteppedNetworks, graph.NetworkCount);
            GearSimStepper.Step(graph);
            return diff;
        }

        // 需給確定後の過負荷判定。破断は予約されるだけなので、反復中に集合は変わらない
        // Overload checks on settled values; breakage is only reserved, so the set never changes during iteration
        internal void TickOverloadChecks()
        {
            foreach (var target in _overloadTickTargets) target.TickOverloadCheck();
        }

        // 毎tick駆動が要る発電機へ、確定済みの負荷率を渡して燃料消費と出力更新を進める
        // Feeds the settled load rate to generators needing per-tick driving, advancing fuel and output
        internal void ConsumeContinuousGeneratorTicks()
        {
            var generators = _binding.ContinuousGenerators;
            var networkIndices = _binding.ContinuousGeneratorNetworkIndices;
            var states = _binding.Graph.NetworkStates;
            for (var i = 0; i < generators.Length; i++) generators[i].ConsumeGeneratorTick(states[networkIndices[i]].NetworkLoadRate);
        }

        // このtickに計算し直した網の歯車へ、状態変化の通知を促す
        // Prompts state-change notification on the gears of networks recomputed this tick
        internal void NotifySteppedGearStates()
        {
            var graph = _binding.Graph;
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                if (!_binding.SteppedNetworks[n]) continue;
                for (var m = graph.NetworkGearStarts[n]; m < graph.NetworkGearStarts[n + 1]; m++) _binding.Gears[graph.NetworkGears[m]].NotifyStateChanged();
            }
        }
    }
}
