using System;
using System.IO;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.EnergySystem;
using Game.Gear.Common;
using Game.Paths;
using Game.SaveLoad;
using Game.SaveLoad.Interface;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util.EnergySystem;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear
{
    public class ElectricToGearGeneratorTest
    {
        [Test]
        public void FullChargeOutputsRatedAndPartialChargePulses()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));

            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);
            var c = block.GetComponent<ElectricToGearGeneratorComponent>();
            var param = (ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam;

            var mode0 = param.OutputModes[0]; // rpm 60, torque 50, power 30
            var mode1 = param.OutputModes[1]; // rpm 120, torque 100, power 100

            // 初期はバッテリーが空なので満容量分を要求し、出力はしない
            // The empty battery initially demands its full capacity and produces no output
            Assert.AreEqual(mode0.RequiredPower, c.RequestEnergy.AsPrimitive(), 0.001f);
            Assert.AreEqual(0f, c.GenerateRpm.AsPrimitive(), 0.001f);

            // 供給率1の電力tickで満充電になり、定格RPM・定格トルクを出力する
            // A rate-1 electric tick fully charges the battery, outputting the rated RPM and torque
            c.OnElectricTickPostProcess(FullRateStats(mode0.RequiredPower));
            Assert.AreEqual(mode0.Rpm, c.GenerateRpm.AsPrimitive(), 0.001f);
            Assert.AreEqual(mode0.Torque, c.GenerateTorque.AsPrimitive(), 0.01f);

            // 出力tickで1tick分のバッテリーを全消費し残量0・出力停止
            // The output tick consumes the whole one-tick battery, stopping the output at zero remainder
            c.ConsumeGeneratorTick(1f);
            Assert.AreEqual(0f, c.GenerateRpm.AsPrimitive(), 0.001f);
            Assert.AreEqual(0f, c.GenerateTorque.AsPrimitive(), 0.01f);

            // 供給率0.5では半分だけ充電され、次tickの要求は残り半分になる
            // At rate 0.5 the battery charges halfway and requests only the remaining half next tick
            c.OnElectricTickPostProcess(HalfRateStats(mode0.RequiredPower));
            Assert.AreEqual(0f, c.GenerateTorque.AsPrimitive(), 0.01f);
            Assert.AreEqual(mode0.RequiredPower * 0.5f, c.RequestEnergy.AsPrimitive(), 0.001f);

            // 残量要求を全量供給すると満充電になり、要求は0になる
            // Fully supplying the remaining demand completes the charge and reduces demand to zero
            c.OnElectricTickPostProcess(FullRateStats(c.RequestEnergy.AsPrimitive()));
            Assert.AreEqual(mode0.Torque, c.GenerateTorque.AsPrimitive(), 0.01f);
            Assert.AreEqual(0f, c.RequestEnergy.AsPrimitive(), 0.001f);
            c.ConsumeGeneratorTick(1f);

            // 部分充電のままモードを切り替えると要求電力が新モードへ変わり、満充電まで出力しない
            // Switching modes while partially charged updates the demand and keeps the output off until fully charged
            c.OnElectricTickPostProcess(HalfRateStats(mode0.RequiredPower));
            c.SetSelectedMode(1);
            Assert.AreEqual(mode1.RequiredPower - mode0.RequiredPower * 0.5f, c.RequestEnergy.AsPrimitive(), 0.001f);
            Assert.AreEqual(0f, c.GenerateTorque.AsPrimitive(), 0.01f);

            // 供給率1の電力tickで満充電になり、新モードの定格を出力（トルクドループなし）
            // A rate-1 electric tick fills the battery and outputs the new mode rated values (no torque droop)
            c.OnElectricTickPostProcess(FullRateStats(c.RequestEnergy.AsPrimitive()));
            Assert.AreEqual(mode1.Torque, c.GenerateTorque.AsPrimitive(), 0.01f);
            Assert.AreEqual(mode1.Rpm, c.GenerateRpm.AsPrimitive(), 0.001f);

            Assert.IsFalse(c.SetSelectedMode(99));
            Assert.AreEqual(1, c.SelectedIndex);
            Assert.IsFalse(c.SetSelectedMode(-1));
            Assert.AreEqual(1, c.SelectedIndex);

            // 出力後に供給率0が続くと充電されず出力は止まったまま
            // After the output tick, continued rate-0 ticks charge nothing and the output stays off
            c.ConsumeGeneratorTick(1f);
            c.OnElectricTickPostProcess(ZeroRateStats(mode1.RequiredPower));
            Assert.AreEqual(0f, c.GenerateTorque.AsPrimitive(), 0.01f);
            Assert.AreEqual(0f, c.GenerateRpm.AsPrimitive(), 0.001f);

            #region Internal

            // 供給率のみが充電量を決めるため、統計は率だけ変えた固定形で渡す
            // Only the supply rate drives charging, so the statistics are fixed shapes varying just the rate
            ElectricNetworkStatistics FullRateStats(double requiredPower) => new((float)requiredPower, (float)requiredPower, 1f, 1);
            ElectricNetworkStatistics HalfRateStats(double requiredPower) => new((float)requiredPower * 0.5f, (float)requiredPower, 0.5f, 1);
            ElectricNetworkStatistics ZeroRateStats(double requiredPower) => new(0f, (float)requiredPower, 0f, 1);

            #endregion
        }

        [Test]
        public void SelectedIndexSurvivesSaveLoad()
        {
            // ロードは原本をセーブの隣のbackup/へ退避するので、リポジトリ内でなく使い捨ての一時ディレクトリに置く
            // Load archives the original into backup/ beside the save, so the save lives in a throwaway temp directory rather than the repository
            var saveDirectory = Path.Combine(Path.GetTempPath(), $"moorestech-electric-to-gear-{Guid.NewGuid():N}");
            var savePath = Path.Combine(saveDirectory, "save.json");

            var (_, saveServiceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory)
            {
                worldDataDirectory = WorldDataDirectory.FromServerDataMap(TestModDirectory.ForUnitTestModDirectory, savePath),
            });
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);
            block.GetComponent<ElectricToGearGeneratorComponent>().SetSelectedMode(2);

            // 保存パスは options の worldDataDirectory(=savePath)で設定済み。coordinatorへ要求しtick末尾で実行
            // The save path is set via options' worldDataDirectory (=savePath); request the coordinator and run at tick end
            saveServiceProvider.GetRequiredService<IWorldSaveRequest>().RequestSave();
            GameUpdater.UpdateOneTick();
            saveServiceProvider.GetRequiredService<WorldSaveCoordinator>().WaitForPendingWrites();

            var (_, loadServiceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory)
            {
                worldDataDirectory = WorldDataDirectory.FromServerDataMap(TestModDirectory.ForUnitTestModDirectory, savePath),
            });
            loadServiceProvider.GetService<IWorldSaveDataLoader>().LoadOrInitialize();

            var reloaded = ServerContext.WorldBlockDatastore.GetBlock(Vector3Int.zero);
            Directory.Delete(saveDirectory, true);

            Assert.AreEqual(2, reloaded.GetComponent<ElectricToGearGeneratorComponent>().SelectedIndex);
        }

        [Test]
        public void UnpoweredMotorDoesNotDominateGearNetwork()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;

            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var motorBlock);
            var motor = motorBlock.GetComponent<ElectricToGearGeneratorComponent>();
            motor.SetSelectedMode(2); // rpm 240 but unpowered → fulfillment 0

            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(1, 0, 0), BlockDirection.East, Array.Empty<BlockCreateParam>(), out var driveBlock);

            GameUpdater.UpdateOneTick();

            Assert.AreNotEqual(240f, motor.CurrentRpm.AsPrimitive());
            Assert.AreEqual(0f, motor.GenerateRpm.AsPrimitive(), 0.001f);
        }

        // モーター1台だけの網でも、歯車 tick の後(ブロック更新・搬送・tick 末尾)に消費側が読む回転数は定格のまま
        // Even in a network driven by a single motor, the RPM consumers read after the gear tick (block updates, transport, tick end) stays at the rated value
        // ConsumeGeneratorTick がバッテリーを使い切って GenerateRpm を 0 に戻しても、網は RunTick で凍結した原点 RPM(ADR 0084 F3)で回る
        // Although ConsumeGeneratorTick empties the battery and returns GenerateRpm to 0, the network turns at the origin RPM frozen at RunTick (ADR 0084 F3)
        [Test]
        public void MotorAloneKeepsConsumersTurningAfterTheGearTick()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;

            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var motorBlock);
            // 小歯車は 10 RPM 超で過負荷破断するので、破断しない軸を噛ませる
            // The small gear breaks from overload above 10 RPM, so a shaft that never breaks is meshed instead
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var gearBlock);
            var motor = motorBlock.GetComponent<ElectricToGearGeneratorComponent>();
            var gear = gearBlock.GetComponent<IGearEnergyTransformer>();
            var param = (ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam;
            var mode0 = param.OutputModes[0];
            var powerSource = ElectricWireTestUtil.WirePower(Vector3Int.zero, new Vector3Int(0, 0, 5), mode0.RequiredPower);

            // 歯車tick末尾では実残量が0でも、定格RPMと充電直後の表示率を維持する
            // At gear tick end, rated RPM and the post-charge display rate stay intact even with an empty battery
            for (var tick = 0; tick < 3; tick++)
            {
                GameUpdater.UpdateOneTick();
                Assert.AreEqual(0f, motor.GenerateRpm.AsPrimitive(), 0.001f, $"battery is spent by the end of tick {tick}");
                Assert.AreEqual(mode0.Rpm, motor.CurrentRpm.AsPrimitive(), 0.001f, $"motor turns at the rated RPM at the end of tick {tick}");
                Assert.Greater(gear.CurrentRpm.AsPrimitive(), 0f, $"the meshed gear turns at the end of tick {tick}");
                var detail = ReadMotorDetail();
                Assert.AreEqual(0f, detail.BatteryRemaining, $"actual battery remainder at the end of tick {tick}");
                Assert.AreEqual(1f, detail.ElectricFulfillmentRate, 0.001f, $"displayed charge rate at the end of tick {tick}");
            }

            // 停電で表示を0に戻し、半分の給電で50%まで戻ることを確かめる
            // The display drops to zero on power loss and returns to 50% on half power
            powerSource.SetPower(new ElectricPower(0f));
            GameUpdater.UpdateOneTick();
            Assert.AreEqual(0f, ReadMotorDetail().ElectricFulfillmentRate);
            powerSource.SetPower(new ElectricPower(mode0.RequiredPower * 0.5f));
            GameUpdater.UpdateOneTick();
            Assert.AreEqual(0.5f, ReadMotorDetail().ElectricFulfillmentRate, 0.001f);

            #region Internal

            ElectricToGearGeneratorBlockStateDetail ReadMotorDetail() => MessagePackSerializer.Deserialize<ElectricToGearGeneratorBlockStateDetail>(motor.GetBlockStateDetails()[0].Value);

            #endregion
        }

        [Test]
        public void TorqueZeroModeKeepsRpmZeroEvenWhenFullyPowered()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));

            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);
            var c = block.GetComponent<ElectricToGearGeneratorComponent>();
            var param = (ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam;

            // index 3 = rpm 60, torque 0, requiredPower 10。トルク0モードを満充足にする。
            // index 3 is the torque-0 mode; supply it to full fulfillment.
            var mode3 = param.OutputModes[3];
            c.SetSelectedMode(3);
            c.OnElectricTickPostProcess(new ElectricNetworkStatistics(mode3.RequiredPower, mode3.RequiredPower, 1f, 1));

            // 満充足でもトルク0なら GenerateRpm は0（実効トルクゲート）。網の最速起点を奪わない。
            // Even at full fulfillment, a torque-0 mode yields GenerateRpm 0 (effective-torque gate); never dominates the network.
            Assert.AreEqual(0f, c.GenerateTorque.AsPrimitive(), 0.001f);
            Assert.AreEqual(0f, c.GenerateRpm.AsPrimitive(), 0.001f);
        }

        [Test]
        public void ModeSwitchFiresOnChangeBlockState()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);

            var observable = block.GetComponent<IBlockStateObservable>();
            var fired = 0;
            using var _ = observable.OnChangeBlockState.Subscribe(__ => fired++);

            var before = fired;
            block.GetComponent<ElectricToGearGeneratorComponent>().SetSelectedMode(2);
            Assert.Greater(fired, before, "SetSelectedMode で OnChangeBlockState が発火していない");
        }
    }
}
