using System;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.EnergySystem;
using MessagePack;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util.EnergySystem;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear
{
    // 回転生成機の状態通知が、配る中身(消費電力・充電量)の変化をクライアントへ漏らさず届けることを確かめる
    // Verifies the electric-to-gear generator's state notifications deliver every change of what it publishes (consumed power, battery)
    public class ElectricToGearGeneratorStateNotificationTest
    {
        [Test]
        public void 電源が落ちた次のtickに消費電力0を通知し以後は通知しない()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.TestElectricToGearGenerator, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);
            var converter = block.GetComponent<ElectricToGearGeneratorComponent>();
            var param = (ElectricToGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestElectricToGearGenerator).BlockParam;
            var powerSource = ElectricWireTestUtil.WirePower(Vector3Int.zero, new Vector3Int(0, 0, 5), param.OutputModes[0].RequiredPower);

            // 通知を受けた時点の中身を本番(BlockSystem)と同じく即座に読む
            // Read the published detail right at notification time, as the production BlockSystem does
            var notificationCount = 0;
            ElectricToGearGeneratorBlockStateDetail notifiedDetail = null;
            using var subscription = block.GetComponent<IBlockStateObservable>().OnChangeBlockState.Subscribe(_ =>
            {
                notificationCount++;
                notifiedDetail = MessagePackSerializer.Deserialize<ElectricToGearGeneratorBlockStateDetail>(converter.GetBlockStateDetails()[0].Value);
            });

            // 電力ありで数tick充電・出力を繰り返し、正の消費電力が配られた状態にする
            // Charge and output for a few powered ticks so a positive consumed power has been published
            for (var tick = 0; tick < 3; tick++) GameUpdater.UpdateOneTick();
            Assert.Greater(notifiedDetail.ConsumedElectricPower, 0f, "a positive consumed power was published while powered");

            // 電源を落とした次のtickで、消費電力0の中身が通知される
            // On the tick after the power source drops, a detail with zero consumed power is notified
            powerSource.SetPower(new ElectricPower(0));
            var countBeforeOutage = notificationCount;
            GameUpdater.UpdateOneTick();
            Assert.Greater(notificationCount, countBeforeOutage, "the outage tick notifies the state change");
            Assert.AreEqual(0f, notifiedDetail.ConsumedElectricPower, "the notified consumed power is 0 after the outage");

            // 停電が続いて中身が動かないtickは通知しない(無駄な送信を出さない)
            // Further outage ticks that leave the detail unchanged notify nothing (no wasted sends)
            var countAfterOutage = notificationCount;
            for (var tick = 0; tick < 5; tick++) GameUpdater.UpdateOneTick();
            Assert.AreEqual(countAfterOutage, notificationCount, "unchanged outage ticks do not notify");
        }
    }
}
