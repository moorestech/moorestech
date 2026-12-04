using System;
using System.Collections.Generic;
using Game.Block.Blocks.Gear;
using Game.Block.Component;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Microsoft.Extensions.DependencyInjection;
using Mooresmaster.Model.GearConnectOptionModule;
using Mooresmaster.Model.GearModule;
using NUnit.Framework;
using Server.Boot;
using Tests.CombinedTest.Core.Gear.Characterization;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Tests.CombinedTest.Core.Gear.Allocation
{
    // 網の計算(StepNetwork)が毎tick走る場面で、歯車tick(GearTickUpdater.Update)が確保しないことを確かめる(ADR 0109)
    // Verifies the gear tick (GearTickUpdater.Update) allocates nothing while the network computation (StepNetwork) runs every tick (ADR 0109)
    // 測る: 差分の適用・原点の切り替え(探索のやり直し)・複数発電機の網・停止の枝(Rocked・OverRequirePower・NoGeneration)と通常の枝。測らない: 入力を変える側(反射で値を入れるテスト補助)
    // Measured: diff application, origin switch (traversal rebuild), a multi-generator network, the stop branches (Rocked, OverRequirePower, NoGeneration) and the normal branch. Not measured: the input side (test helpers that set values by reflection)
    public class GearTickAllocationBranchTest
    {
        private const int WarmUpTicks = 48;
        private const int MeasuredTicks = 48;

        [Test]
        public void 原点の切り替えと停止の枝を毎tick計算する歯車tickも確保しない()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;

            // 網A: 歯車機械に発電機を2台つなぎ、速い方(原点)を毎tick入れ替える
            // Network A: two generators joined to a gear machine, swapping the faster one (the origin) every tick
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machineA);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var firstGeneratorBlock);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 30), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var secondGeneratorBlock);
            ConnectWithoutReversal(machineA, secondGeneratorBlock);

            // 網B: 回転数の合わない輪を作り、Rocked の枝に毎tick入れる
            // Network B: a cycle whose rpm cannot agree, entering the Rocked branch every tick
            world.TryAddBlock(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(10, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var rockedGeneratorBlock);
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(10, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var shaft);
            world.TryAddBlock(ForUnitTestModBlockId.BigGear, new Vector3Int(9, -1, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(12, 0, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var smallGear);
            GearCharacterizationWorlds.ForceConnectGear(shaft, smallGear);

            // 網C: 歯車機械と発電機1台。通常・供給不足・供給0を順に回す
            // Network C: a gear machine with one generator, cycling normal, short supply and zero supply
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, new Vector3Int(20, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machineC);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(20, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var stopGeneratorBlock);

            var firstGenerator = firstGeneratorBlock.GetComponent<SimpleGearGeneratorComponent>();
            var secondGenerator = secondGeneratorBlock.GetComponent<SimpleGearGeneratorComponent>();
            var rockedGenerator = rockedGeneratorBlock.GetComponent<SimpleGearGeneratorComponent>();
            var stopGenerator = stopGeneratorBlock.GetComponent<SimpleGearGeneratorComponent>();
            var datastore = serviceProvider.GetService<GearNetworkDatastore>();
            var updater = serviceProvider.GetService<GearTickUpdater>();
            datastore.MarkTopologyDirty();
            datastore.RebuildIfDirty();

            // 記録器の列と網の配列が伸び切るまで、同じ入力の回し方で先に回す
            // Run the same input cycle first until the recorder columns and graph arrays have grown as far as they will
            for (var tick = 0; tick < WarmUpTicks; tick++)
            {
                ChangeInputs(tick);
                updater.Update();
            }

            // 計測したtickで実際に入った枝を計測の外で集める(枝に入らずに通るのを防ぐ)
            // Collect the branches the measured ticks actually took, outside the measurement (guards against passing without entering them)
            var stopReasonsC = new HashSet<GearNetworkStopReason>();
            var stopReasonsB = new HashSet<GearNetworkStopReason>();
            var machineARpms = new HashSet<float>();
            var stopReasonsA = new HashSet<GearNetworkStopReason>();
            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                ChangeInputs(tick);
                Assert.That(updater.Update, Is.Not.AllocatingGCMemory(), $"tick {tick} allocated");
                stopReasonsC.Add(StopReasonOf(machineC));
                stopReasonsB.Add(StopReasonOf(rockedGeneratorBlock));
                stopReasonsA.Add(StopReasonOf(machineA));
                machineARpms.Add(machineA.GetComponent<GearEnergyTransformer>().CurrentRpm.AsPrimitive());
            }

            CollectionAssert.IsSupersetOf(stopReasonsC, new[] { GearNetworkStopReason.None, GearNetworkStopReason.OverRequirePower, GearNetworkStopReason.NoGeneration }, "network C entered each stop branch and the normal branch");
            CollectionAssert.AreEquivalent(new[] { GearNetworkStopReason.Rocked }, stopReasonsB, "network B was computed as rocked");
            CollectionAssert.AreEquivalent(new[] { GearNetworkStopReason.None }, stopReasonsA, "network A runs normally");
            Assert.AreEqual(2, machineARpms.Count, "network A was computed from each origin in turn");

            #region Internal

            void ChangeInputs(int tick)
            {
                // 網A: 偶数tickは1台目(10rpm)、奇数tickは2台目(8rpm)が速い。原点の回転数が違うので機械の回転数も替わる
                // Network A: the first generator (10 rpm) is faster on even ticks, the second (8 rpm) on odd ticks; the origin rpm differs, so the machine rpm changes too
                var firstIsFaster = tick % 2 == 0;
                firstGenerator.SetGenerateRpm(firstIsFaster ? 10f : 4f);
                secondGenerator.SetGenerateRpm(firstIsFaster ? 5f : 8f);
                rockedGenerator.SetGenerateRpm(firstIsFaster ? 10f : 5f);

                // 網C: 通常 → 供給不足 → 供給0 の順に回す
                // Network C: cycle normal → short supply → zero supply
                switch (tick % 3)
                {
                    case 0:
                        stopGenerator.SetGenerateRpm(10f);
                        stopGenerator.SetGenerateTorque(1000f);
                        break;
                    case 1:
                        stopGenerator.SetGenerateTorque(0.001f);
                        break;
                    default:
                        stopGenerator.SetGenerateRpm(0f);
                        break;
                }
            }

            // 向きを反転しない接続を両方向に足す(ForceConnectGearの反転なし版。反転すると1台目と向きが食い違いRockedになる)
            // Adds a non-reversing connection both ways (ForceConnectGear without reversal; reversing would make the direction disagree with the first generator and rock the network)
            void ConnectWithoutReversal(IBlock gear1, IBlock gear2)
            {
                var gear1Targets = (Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear1.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>().ConnectedTargets;
                var gear2Targets = (Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear2.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>().ConnectedTargets;
                gear1Targets.Add(gear2.GetComponent<IGearEnergyTransformer>(), new ConnectedInfo(CreateConnector(0), CreateConnector(1), gear2));
                gear2Targets.Add(gear1.GetComponent<IGearEnergyTransformer>(), new ConnectedInfo(CreateConnector(0), CreateConnector(1), gear1));
            }

            GearConnectsElement CreateConnector(int index)
            {
                return new GearConnectsElement(index, Guid.NewGuid(), null, Vector3Int.zero, Array.Empty<Vector3Int>(), new GearConnectOption(false, null));
            }

            GearNetworkStopReason StopReasonOf(IBlock block)
            {
                return ServerContext.GetService<IGearNetworkDatastore>().GetGearNetwork(block.BlockInstanceId).CurrentGearNetworkInfo.StopReason;
            }

            #endregion
        }
    }
}
