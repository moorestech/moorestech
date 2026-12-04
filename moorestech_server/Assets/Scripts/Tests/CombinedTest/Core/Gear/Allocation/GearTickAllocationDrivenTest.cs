using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Master;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.EnergySystem;
using Game.Gear.Common;
using Game.Gear.Tick;
using Game.World.Interface.DataStore;
using Microsoft.Extensions.DependencyInjection;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Tests.CombinedTest.Core.Gear.Allocation
{
    // 過負荷の判定と毎tick駆動の発電機を含む歯車tick(GearTickUpdater.Update)が確保しないことを確かめる(ADR 0109)
    // Verifies the gear tick (GearTickUpdater.Update) including overload checks and a per-tick driven generator allocates nothing (ADR 0109)
    // 測る: 過負荷の判定の中身(CurrentRpm・CurrentTorque)、回転生成機のConsumeGeneratorTick(出力の反転→記録・状態通知のOnNext)、出力が毎tick動く網の計算
    // Measured: the body of the overload check (CurrentRpm, CurrentTorque), the electric-to-gear generator's ConsumeGeneratorTick (output flip → record, the state notification's OnNext) and the computation of a network whose output moves every tick
    // 測らない: 状態通知の購読者(BlockSystemの状態の直列化は送信の範囲)。そのため回転生成機はブロックに入れず、購読者の無いコンポーネント単体で網へ登録する。電力tickの充電も範囲外で、計測の外で呼ぶ
    // Not measured: subscribers of the state notification (BlockSystem's state serialization belongs to sending), so the generator is registered alone without a block and without subscribers; the electric-tick charge is out of scope and is called outside the measurement
    // 燃料の歯車発電機は、ブロックに入れると通知の購読者(直列化)が付き、単体で組むにはインベントリ等の組み立てが要るので含めていない
    // The fuel gear generator is not included: inside a block it gets the serializing subscriber, and building it alone needs its inventory and other wiring
    public class GearTickAllocationDrivenTest
    {
        private const int WarmUpTicks = 50;
        private const int MeasuredTicks = 50;
        private static readonly Vector3Int OverloadGearPos = new(1, 0, 0);

        [Test]
        public void 過負荷の判定と毎tick駆動の回転生成機を含む歯車tickも確保しない()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;

            // 過負荷が有効な小歯車を、閾値(回転数・トルク10)を下回る発電機で回す。壊れず毎回判定の中身まで進む
            // Drive the overload-enabled small gear below its thresholds (rpm and torque 10); it never breaks and every check reaches its body
            world.TryAddBlock(ForUnitTestModBlockId.SmallGear, OverloadGearPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(1, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generatorBlock);
            var generator = generatorBlock.GetComponent<SimpleGearGeneratorComponent>();
            generator.SetGenerateRpm(1f);
            generator.SetGenerateTorque(1000f);

            // 回転生成機を購読者なしの単体で網へ登録する(基底のctorがAddGearする)
            // Register the electric-to-gear generator alone without subscribers (the base ctor calls AddGear)
            var param = (ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam;
            var converter = new ElectricToGearGeneratorComponent(param, BlockInstanceId.Create(), new NoConnectionGearConnector());
            var fullSupply = new ElectricNetworkStatistics(param.OutputModes[0].RequiredPower, param.OutputModes[0].RequiredPower, 1f, 1);

            var datastore = serviceProvider.GetService<GearNetworkDatastore>();
            var updater = serviceProvider.GetService<GearTickUpdater>();
            datastore.RebuildIfDirty();
            Assert.AreEqual(1, OverloadTargetCount(datastore), "the small gear is in the overload sweep");

            for (var tick = 0; tick < WarmUpTicks; tick++)
            {
                converter.OnElectricTickPostProcess(fullSupply);
                updater.Update();
            }

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                // 電力tickで満充電にして出力を立て、歯車tickのConsumeGeneratorTickで落とす(毎tick反転する)
                // Charge fully on the electric tick to raise the output, and let the gear tick's ConsumeGeneratorTick drop it (it flips every tick)
                converter.OnElectricTickPostProcess(fullSupply);
                Assert.Greater(converter.GenerateRpm.AsPrimitive(), 0f, $"tick {tick} the converter outputs before the gear tick");

                Assert.That(updater.Update, Is.Not.AllocatingGCMemory(), $"tick {tick} allocated");

                Assert.AreEqual(0f, converter.GenerateRpm.AsPrimitive(), $"tick {tick} the gear tick drove the converter's ConsumeGeneratorTick");
                Assert.IsTrue(world.Exists(OverloadGearPos), $"tick {tick} the small gear did not break");
            }
        }

        // 過負荷の掃引に登録された数。登録は非公開の集合なので計測の外で反射で読む
        // The number registered in the overload sweep; the set is private, so it is read by reflection outside the measurement
        private static int OverloadTargetCount(GearNetworkDatastore datastore)
        {
            var field = typeof(GearNetworkDatastore).GetField("_overloadTickTargets", BindingFlags.Instance | BindingFlags.NonPublic);
            return ((HashSet<IGearOverloadTickTarget>)field.GetValue(datastore)).Count;
        }

        // 隣の歯車を持たないコネクタ。回転生成機を1台だけの網にする
        // A connector with no neighbouring gear, leaving the generator alone in its network
        private sealed class NoConnectionGearConnector : IBlockConnectorComponent<IGearEnergyTransformer>
        {
            public IReadOnlyDictionary<IGearEnergyTransformer, ConnectedInfo> ConnectedTargets { get; } = new Dictionary<IGearEnergyTransformer, ConnectedInfo>();
            public bool IsDestroy { get; private set; }

            public void Destroy()
            {
                IsDestroy = true;
            }
        }
    }
}
