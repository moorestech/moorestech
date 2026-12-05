using System;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Tests.CombinedTest.Core.Gear.Allocation
{
    // 入力が変わらない歯車tickと、入力の通知→記録→1網の計算が確保しないことを確かめる(ADR 0109)
    // Verifies a gear tick with unchanged inputs, and the input notify → record → one-network computation, allocate nothing (ADR 0109)
    // 原点の切り替え・停止の枝はGearTickAllocationBranchTest、過負荷の判定と毎tick駆動の発電機はGearTickAllocationDrivenTestが測る
    // The origin switch and stop branches are measured by GearTickAllocationBranchTest; overload checks and the per-tick driven generator by GearTickAllocationDrivenTest
    // 計器はUnity Test FrameworkのIs.Not.AllocatingGCMemory(現スレッドのGC.Allocサンプル数)。Profiler.GetMonoUsedSizeLongは32バイト×2000回でも差が0で使えない(実測)
    // The meter is UTF's Is.Not.AllocatingGCMemory (GC.Alloc samples on this thread); Profiler.GetMonoUsedSizeLong showed 0 even for 2000 x 32 bytes (measured)
    public class GearTickAllocationTest
    {
        private const int MeasuredTicks = 50;

        [Test]
        public void 入力が変わらない歯車tickは確保しない()
        {
            // 計算はdirtyな網だけ。ここは何も変わらないtickが何もしないことを守る
            // Only dirty networks are computed; this guards that a tick where nothing changed does nothing
            var (gearTickUpdater, _, _) = CreateWorld();

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                Assert.That(gearTickUpdater.Update, Is.Not.AllocatingGCMemory(), $"tick {tick} allocated");
            }
        }

        [Test]
        public void 発電機の出力と消費側の要求が毎tick変わる歯車tickも確保しない()
        {
            var (gearTickUpdater, generator, machine) = CreateWorld();

            // 計測と同じ入力の回し方で先に回し、初回だけの確保(呼び出し経路の初期化など)を計測から外す
            // Run the same input cycle first so one-time allocations (such as first-call initialization) fall outside the measurement
            var torqueRequestRate = 0.5f;
            for (var tick = 0; tick < MeasuredTicks; tick++) ChangeInputsAndTick();

            // 計測したtickが本当に入力の変化を記録したかを、計測の外で差分を流して確かめる(空の差分で通るのを防ぐ)
            // Publish the diff outside the measurement to prove each measured tick really recorded the input changes (guards against passing on an empty diff)
            var publishedGeneratorOutputCount = 0;
            var publishedTorqueRequestRateCount = 0;
            using var subscription = gearTickUpdater.OnTickDiffPublished.Subscribe(diff =>
            {
                publishedGeneratorOutputCount = diff.GeneratorOutputCount;
                publishedTorqueRequestRateCount = diff.TorqueRequestRateCount;
            });

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                // 入力の変更(通知→記録)と歯車tickをまとめて計る
                // Measure the input change (notify → record) and the gear tick together
                Assert.That(ChangeInputsAndTick, Is.Not.AllocatingGCMemory(), $"tick {tick} allocated");
                gearTickUpdater.PublishTickDiff();
                Assert.AreEqual(1, publishedGeneratorOutputCount, $"tick {tick} recorded the generator output");
                Assert.AreEqual(1, publishedTorqueRequestRateCount, $"tick {tick} recorded the torque request rate");
            }

            #region Internal

            void ChangeInputsAndTick()
            {
                torqueRequestRate = torqueRequestRate == 0.5f ? 1f : 0.5f;
                machine.SetTorqueRequestRate(torqueRequestRate);
                ServerContext.GetService<IGearNetworkDatastore>().NotifyGeneratorOutputChanged(generator);
                gearTickUpdater.Update();
            }

            #endregion
        }

        // 対照: 1tickあたり32バイトの確保を計器が拾うことを確かめる(拾えない計器では上の2つのテストが何も守らない)
        // Control: the meter must catch a 32-byte allocation per tick (a meter that cannot would make the two tests above guard nothing)
        [Test]
        public void 計器は1tickあたり32バイトの確保を拾う()
        {
            var (gearTickUpdater, _, _) = CreateWorld();

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                Assert.That(UpdateAndAllocate, Is.AllocatingGCMemory(), $"tick {tick} allocation is detected");
            }

            #region Internal

            void UpdateAndAllocate()
            {
                gearTickUpdater.Update();
                _smallAllocation = new byte[32];
            }

            #endregion
        }

        // 対照の確保が最適化で消えないよう、フィールドへ置く
        // Holds the control allocation in a field so it is not optimized away
        private byte[] _smallAllocation;

        // 歯車機械＋発電機の網と、発電機—シャフト—大歯車—小歯車の網を置き、計測の前に網を作って暖機する
        // Places a machine-with-generator network and a generator - shaft - big gear - small gear network, builds the graph and warms up before measuring
        private static (GearTickUpdater updater, SimpleGearGeneratorComponent generator, GearEnergyTransformer machine) CreateWorld()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machineBlock);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generatorBlock);
            world.TryAddBlock(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(10, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(10, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.BigGear, new Vector3Int(9, -1, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(12, 0, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);

            var generator = generatorBlock.GetComponent<SimpleGearGeneratorComponent>();
            generator.SetGenerateRpm(10f);
            generator.SetGenerateTorque(100f);
            var updater = serviceProvider.GetService<GearTickUpdater>();
            serviceProvider.GetService<GearNetworkDatastore>().RebuildIfDirty();
            for (var tick = 0; tick < MeasuredTicks; tick++) updater.Update();
            return (updater, generator, machineBlock.GetComponent<GearEnergyTransformer>());
        }
    }
}
