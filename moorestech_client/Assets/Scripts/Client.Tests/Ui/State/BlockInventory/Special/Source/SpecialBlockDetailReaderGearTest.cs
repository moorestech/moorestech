using System;
using Client.Game.InGame.BeltTransport;
using Client.Game.InGame.BeltTransport.Statistics;
using Client.Tests.Ui.State.BlockInventory.Common;
using Client.Tests.Ui.State.BlockInventory.Family;
using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Logic.Detail;
using Client.Ui.State.BlockInventory.Special.Details;
using Client.Ui.State.BlockInventory.Special.Source;
using Core.Master;
using Game.Block.Blocks.GearToElectric;
using Game.EnergySystem;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.BlocksModule;
using Mooresmaster.Model.GearConsumptionModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using UnityEngine;

namespace Client.Tests.Ui.State.BlockInventory.Special.Source
{
    /// <summary>
    /// 歯車と回転発電機の詳細を実マスタとサーバーの状態から読む規則を確かめる（L0）
    /// Verifies reading gear and gear-to-electric details from the real master and the server state (L0)
    /// </summary>
    public class SpecialBlockDetailReaderGearTest
    {
        private readonly FakeGearReplicaReader _gearReplica = new();
        private readonly BeltTransportClientCache _beltCache = new(new BeltSegmentExitStatisticsTable());
        private TrackedBlockHarness _harness;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _harness = new TrackedBlockHarness();
        }

        [TearDown]
        public void TearDown()
        {
            _harness.Dispose();
        }

        [Test]
        public void 消費側の基準RPMは実マスタの値で役割はサーバーに従う()
        {
            var master = GearConsumerMaster();
            Assert.AreEqual(10f, (float)((IGearConsumptionParam)master.BlockParam).GearConsumption.BaseRpm, 0.001f, "テスト前提: 歯車機械の基準 RPM は 10");

            var consumer = Read(master, new GearRotationReading(true, 12.5f, 3f, GearRole.Consumer), out var consumerAnomaly);
            Assert.IsTrue(consumer.TryGetGear(out var consumerGear));
            Assert.AreEqual(10.0, ((ConsumerGearDetail)consumerGear).BaseRpm, 0.001);
            Assert.AreEqual(12.5, consumerGear.CurrentRpm, 0.001);
            Assert.IsNull(consumerAnomaly);

            // 消費パラメータを持つマスタでも、サーバーが発電機と言えば基準 RPM を持たない
            // Even with a consumption param, a server-declared generator carries no base RPM
            var generator = Read(master, new GearRotationReading(true, 20f, 5f, GearRole.Generator), out _);
            Assert.IsTrue(generator.TryGetGear(out var generatorGear));
            Assert.IsInstanceOf<GeneratorGearDetail>(generatorGear);
        }

        [Test]
        public void 消費パラメータの無いマスタで消費側と言われたら歯車行を出さず食い違いを返す()
        {
            var master = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.SimpleGearGenerator);

            var detail = Read(master, new GearRotationReading(true, 1f, 2f, GearRole.Consumer), out var anomaly);

            Assert.IsFalse(detail.TryGetGear(out _));
            StringAssert.Contains("GearRole.Consumer", anomaly);
        }

        [Test]
        public void 回転発電機の最大値は実マスタから引き供給と状態はサーバーの値()
        {
            var master = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestGearToElectricGenerator);
            Assert.AreEqual(100f, ((GearToElectricGeneratorBlockParam)master.BlockParam).MaxGeneratedPower, 0.001f, "テスト前提: 最大発電は 100");
            var state = new GearToElectricGeneratorBlockStateDetail(true, new RPM(120f), new Torque(100f), new ElectricPower(72f), GearToElectricGenerationState.Generating);
            var block = _harness.CreateBlock(Vector3Int.zero, master, (GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey, state));

            var detail = SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, Array.Empty<ItemId>(), _gearReplica, out _);

            Assert.IsTrue(detail.TryGetGearToElectric(out var generator));
            Assert.AreEqual(100.0, generator.MaxGeneratedPower, 0.001);
            Assert.AreEqual(72.0, generator.SuppliedPower, 0.001);
            Assert.AreEqual(GearToElectricDisplayState.Generating, generator.State);
        }

        [Test]
        public void 歯車の複製に居ないブロックは歯車の行も歯車網の区画も出さない()
        {
            var master = GearConsumerMaster();
            var block = _harness.CreateBlock(new Vector3Int(5, 0, 0), master);

            var detail = SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, Array.Empty<ItemId>(), _gearReplica, out var anomaly);

            Assert.IsFalse(detail.TryGetGear(out _));
            Assert.IsFalse(detail.TryGetGearNetwork(out _));
            Assert.IsNull(anomaly);
        }

        [Test]
        public void 歯車網の区画は複製の網の集計から埋まる()
        {
            var master = GearConsumerMaster();
            var block = _harness.CreateBlock(new Vector3Int(6, 0, 0), master);
            _gearReplica.SetGear(block.BlockInstanceId, new GearRotationReading(true, 10f, 1f, GearRole.Consumer), new GearNetworkInfo(30f, 20f, 0f, GearNetworkStopReason.OverRequirePower));

            var detail = SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, Array.Empty<ItemId>(), _gearReplica, out _);

            Assert.IsTrue(detail.TryGetGearNetwork(out var network));
            Assert.AreEqual(30.0, network.TotalRequiredGearPower, 0.001);
            Assert.AreEqual(20.0, network.TotalGenerateGearPower, 0.001);
            Assert.AreEqual(GearNetworkStopReasonKind.OverRequirePower, network.StopReason);
        }

        private static BlockMasterElement GearConsumerMaster()
        {
            return MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.GearMachine);
        }

        private SpecialBlockDetailViewModel Read(BlockMasterElement master, GearRotationReading gear, out string anomaly)
        {
            var block = _harness.CreateBlock(Vector3Int.zero, master);
            _gearReplica.SetGear(block.BlockInstanceId, gear, GearNetworkInfo.CreateEmpty());
            return SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, Array.Empty<ItemId>(), _gearReplica, out anomaly);
        }
    }
}
